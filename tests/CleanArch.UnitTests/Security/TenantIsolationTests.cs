using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Tenants;
using CleanArch.Application.UseCases.Search;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.Infrastructure.Search;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Security;

/// <summary>Cách ly tenant: hai hệ thống dùng chung kho, trùng tên principal vẫn không thấy dữ liệu của nhau.</summary>
public class TenantIsolationTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;
    private static readonly string[] KeToan = ["group:ke-toan"]; // cùng một chuỗi principal ở cả hai tenant

    private readonly TestDb _db = new();

    public TenantIsolationTests()
    {
        // Seed bằng context hệ thống (không giới hạn), rồi truy cập bằng context của từng tenant.
        _db.Context.Tenants.AddRange(new Tenant { Id = TenantA, Code = "a", Name = "A" }, new Tenant { Id = TenantB, Code = "b", Name = "B" });
        _db.Context.Connectors.AddRange(
            new Connector { Name = "Manual", Type = ConnectorType.Manual, TenantId = TenantA },
            new Connector { Name = "Manual", Type = ConnectorType.Manual, TenantId = TenantB });
        _db.Context.SaveChanges();
        AddDocument("Tài liệu của A", TenantA);
        AddDocument("Tài liệu của B", TenantB);
    }

    private long ManualOf(long tenantId) => _db.Context.Connectors.Single(c => c.TenantId == tenantId && c.Type == ConnectorType.Manual).Id;

    private void AddDocument(string title, long tenantId)
    {
        _db.Context.Documents.Add(new Document
        {
            ConnectorId = ManualOf(tenantId), TenantId = tenantId, Title = title, ContentHash = title.PadLeft(64, '0')[..64],
            FilePath = "x", MimeType = FileTypes.Text, Status = DocumentStatus.Done,
            Acls = [new DocumentAcl { Principal = "group:ke-toan" }],
            Chunks = [new DocumentChunk { Ordinal = 0, PageNumber = 1, Text = "báo cáo quyết toán " + title, Embedding = EmbeddingCodec.ToBytes([1, 0, 0]) }]
        });
        _db.Context.SaveChanges();
    }

    private (AppDbContext Db, FakeTenantContext Tenant) As(long tenantId)
    {
        var tenant = new FakeTenantContext(tenantId);
        return (_db.New(tenant), tenant);
    }

    [Theory]
    [InlineData(TenantA, "Tài liệu của A")]
    [InlineData(TenantB, "Tài liệu của B")]
    public async Task Search_SamePrincipalInTwoTenants_OnlyReturnsOwnTenantDocuments(long tenantId, string expectedTitle)
    {
        var (db, tenant) = As(tenantId);
        var search = new EfChunkSearch(db, tenant);

        var keyword = await search.KeywordSearchAsync(KeToan, ["quyết", "toán"], SearchFilter.None, 10);
        var vector = await search.VectorSearchAsync(KeToan, [1, 0, 0], SearchFilter.None, 10, 0f);

        Assert.Equal([expectedTitle], keyword.Select(h => h.DocumentTitle));
        Assert.Equal([expectedTitle], vector.Select(h => h.DocumentTitle));
    }

    [Fact]
    public async Task ChunkSearch_DefenseInDepth_FiltersByTenantEvenIfDbContextIsUnrestricted()
    {
        var search = new EfChunkSearch(_db.New(), new FakeTenantContext(TenantA)); // DbContext không có tenant

        var hits = await search.KeywordSearchAsync(KeToan, ["quyết"], SearchFilter.None, 10);

        Assert.Equal(["Tài liệu của A"], hits.Select(h => h.DocumentTitle));
    }

    [Fact]
    public async Task Repository_CannotListOrFetchOtherTenantsData()
    {
        var (db, _) = As(TenantA);
        var docs = new EfRepository<Document>(db);
        var otherDoc = _db.Context.Documents.Single(d => d.TenantId == TenantB);

        Assert.Null(await docs.GetByIdAsync(otherDoc.Id));
        Assert.Equal(["Tài liệu của A"], (await docs.ListAsync()).Select(d => d.Title));
        Assert.Single(await new EfRepository<Connector>(db).ListAsync());
    }

    [Fact]
    public async Task UserPrincipalMappings_AreScopedPerTenant_AndSameUserKeyIsAllowedInBoth()
    {
        _db.Context.UserPrincipals.AddRange(
            new UserPrincipal { UserKey = "nam", PrincipalCode = "group:ke-toan", TenantId = TenantA },
            new UserPrincipal { UserKey = "nam", PrincipalCode = "group:kinh-doanh", TenantId = TenantB });
        await _db.Context.SaveChangesAsync();

        var (db, _) = As(TenantB);

        Assert.Equal(["group:kinh-doanh"], (await new EfRepository<UserPrincipal>(db).ListAsync()).Select(m => m.PrincipalCode));
    }

    [Fact]
    public async Task NewEntities_AreStampedWithCallersTenant()
    {
        var (db, _) = As(TenantB);
        db.ChatSessions.Add(new ChatSession { UserKey = "nam", Title = "x", LastActivityAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        Assert.Equal(TenantB, _db.Context.ChatSessions.Single().TenantId);
        Assert.Empty(await new EfRepository<ChatSession>(As(TenantA).Db).ListAsync()); // tenant khác không thấy phiên chat
    }

    [Fact]
    public async Task Write_WhenTenantUnresolved_IsRejected()
    {
        var (db, _) = As(0); // chưa xác thực: không có tenant
        db.AuditLogs.Add(new AuditLog { UserKey = "x", Action = "search", At = DateTime.UtcNow });

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Unresolved_Caller_SeesNothing()
    {
        var (db, tenant) = As(0);

        Assert.Empty(await new EfRepository<Document>(db).ListAsync());
        Assert.Empty(await new EfChunkSearch(db, tenant).KeywordSearchAsync(KeToan, ["quyết"], SearchFilter.None, 10));
    }

    [Fact]
    public async Task CreateTenant_CreatesIsolatedManualConnector_AndRejectsDuplicateCode()
    {
        var (db, _) = As(TenantA);
        var handler = new CreateTenantCommandHandler(new EfRepository<Tenant>(db), new EfRepository<Connector>(db), new UnitOfWork(db));

        var created = await handler.Handle(new CreateTenantCommand("Erp-C", "ERP C"), default);
        var duplicate = await handler.Handle(new CreateTenantCommand("erp-c", "ERP C lần hai"), default);

        Assert.True(created.IsSuccess);
        Assert.Equal("erp-c", created.Value!.Code);
        Assert.False(duplicate.IsSuccess);
        var manual = _db.Context.Connectors.Single(c => c.TenantId == created.Value.Id);
        Assert.Equal(ConnectorType.Manual, manual.Type);
    }

    private UploadDocumentCommandHandler UploadAs(long tenantId)
    {
        var (db, _) = As(tenantId);
        return new UploadDocumentCommandHandler(new EfRepository<Document>(db), new EfRepository<IngestJob>(db),
            new EfRepository<Connector>(db), new EfRepository<DocumentAcl>(db),
            new CleanArch.Application.UseCases.Folders.FolderService(new EfRepository<Folder>(db), new EfRepository<FolderAcl>(db),
                new EfRepository<Document>(db), new EfRepository<DocumentAcl>(db), new UnitOfWork(db)),
            new InMemoryFileStore(), new UnitOfWork(db), new FakeIngestSignal());
    }

    private static UploadDocumentCommand Upload(long? connectorId = null) =>
        new("a.txt", new MemoryStream("nội dung mới"u8.ToArray()), ConnectorId: connectorId);

    [Fact]
    public async Task Upload_WithoutConnector_GoesToCallersOwnManualConnectorAndTenant()
    {
        var r = await UploadAs(TenantB).Handle(Upload(), default);

        Assert.True(r.IsSuccess);
        var doc = _db.Context.Documents.Single(d => d.Id == r.Value!.DocumentId);
        Assert.Equal(TenantB, doc.TenantId);
        Assert.Equal(ManualOf(TenantB), doc.ConnectorId);
    }

    [Fact]
    public async Task Upload_ToAnotherTenantsConnector_IsRejected()
    {
        var r = await UploadAs(TenantA).Handle(Upload(ManualOf(TenantB)), default);

        Assert.False(r.IsSuccess);
        Assert.DoesNotContain(_db.Context.Documents, d => d.ConnectorId == ManualOf(TenantB) && d.Title == "a");
    }

    [Fact]
    public async Task SetTenantActive_DefaultTenantCannotBeLocked()
    {
        var handler = new SetTenantActiveCommandHandler(new EfRepository<Tenant>(_db.Context), new UnitOfWork(_db.Context));

        var locked = await handler.Handle(new SetTenantActiveCommand(Tenant.DefaultId, false), default);

        Assert.False(locked.IsSuccess);
    }

    public void Dispose() => _db.Dispose();
}
