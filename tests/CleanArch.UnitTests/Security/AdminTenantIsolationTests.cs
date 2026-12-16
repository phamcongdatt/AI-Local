using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Security;

/// <summary>
/// Quản trị viên của tenant này (JWT role admin + claim tenant) không đọc, sửa, duyệt, khôi phục hay xem nhật ký của tenant kia
/// ở mọi use case dành cho màn quản trị. Bổ sung cho <see cref="TenantIsolationTests"/> (tìm kiếm, tải lên, ánh xạ người dùng).
/// </summary>
public sealed class AdminTenantIsolationTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;
    private static readonly TimeProvider Clock = TimeProvider.System;

    private readonly TestDb _db = new();
    private readonly long _docA, _docB, _trashedA, _trashedB, _pendingA, _pendingB, _failedB;

    public AdminTenantIsolationTests()
    {
        _db.Context.Tenants.AddRange(new Tenant { Id = TenantA, Code = "a", Name = "A" }, new Tenant { Id = TenantB, Code = "b", Name = "B" });
        _db.Context.Connectors.AddRange(
            new Connector { Name = "Manual A", Type = ConnectorType.Manual, TenantId = TenantA },
            new Connector { Name = "Manual B", Type = ConnectorType.Manual, TenantId = TenantB });
        _db.Context.SaveChanges();

        _docA = Add("Tài liệu A", TenantA);
        _docB = Add("Tài liệu B", TenantB);
        _pendingA = Add("Chờ duyệt A", TenantA, d => (d.TrashRequestedBy, d.TrashRequestedAt, d.TrashReason) = ("an", DateTime.UtcNow, "lỗi thời"));
        _pendingB = Add("Chờ duyệt B", TenantB, d => (d.TrashRequestedBy, d.TrashRequestedAt, d.TrashReason) = ("bao", DateTime.UtcNow, "lỗi thời"));
        _trashedA = Add("Thùng rác A", TenantA, Trashed);
        _trashedB = Add("Thùng rác B", TenantB, Trashed);
        _failedB = Add("Lỗi B", TenantB, d => d.Status = DocumentStatus.Failed);

        _db.Context.AuditLogs.AddRange(
            new AuditLog { UserKey = "an", Action = AuditActions.DocumentUpload, At = DateTime.UtcNow, TenantId = TenantA },
            new AuditLog { UserKey = "bao", Action = AuditActions.DocumentUpload, At = DateTime.UtcNow, TenantId = TenantB });
        _db.Context.PrincipalEdges.AddRange(
            new PrincipalEdge { ChildPrincipal = "user:an", ParentPrincipal = "group:a", TenantId = TenantA },
            new PrincipalEdge { ChildPrincipal = "user:bao", ParentPrincipal = "group:b", TenantId = TenantB });
        _db.Context.SaveChanges();
    }

    private static void Trashed(Document d)
    {
        d.IsDeleted = true;
        d.IsCurrent = false;
        d.TrashedBy = "quan-tri";
        d.TrashedAt = DateTime.UtcNow.AddDays(-31);
        d.PurgeAt = DateTime.UtcNow.AddDays(-1); // đã quá hạn 30 ngày
    }

    private long Add(string title, long tenantId, Action<Document>? configure = null)
    {
        var doc = new Document
        {
            ConnectorId = _db.Context.Connectors.Single(c => c.TenantId == tenantId).Id, TenantId = tenantId, Title = title,
            ContentHash = title.PadLeft(64, '0')[..64], FilePath = $"x/{tenantId}/{title}", MimeType = FileTypes.Text, Status = DocumentStatus.Done
        };
        configure?.Invoke(doc);
        _db.Context.Documents.Add(doc);
        _db.Context.SaveChanges();
        return doc.Id;
    }

    private (AppDbContext Db, FakeTenantContext Tenant) As(long tenantId, bool system = false)
    {
        var tenant = new FakeTenantContext(tenantId, system);
        return (_db.New(tenant), tenant);
    }

    private async Task<Document> Raw(long id) =>
        await _db.New().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == id);

    // --- Tài liệu ---

    [Fact]
    public async Task ListDocuments_AdminSeesOnlyOwnTenant()
    {
        var (db, _) = As(TenantA);

        var page = (await new ListDocumentsQueryHandler(new EfRepository<Document>(db)).Handle(new ListDocumentsQuery(PageSize: 200), default)).Value!;

        Assert.DoesNotContain(page.Items, i => i.Id == _docB || i.Id == _pendingB || i.Id == _failedB);
        Assert.Contains(page.Items, i => i.Id == _docA);
    }

    [Fact]
    public async Task GetDocumentAndVersions_OfOtherTenant_AreNotFound()
    {
        var (db, _) = As(TenantA);
        var get = new GetDocumentByIdQueryHandler(new EfRepository<Document>(db), new EfRepository<DocumentChunk>(db), new EfRepository<IngestJob>(db));
        var versions = new GetDocumentVersionsQueryHandler(new EfRepository<Document>(db));

        Assert.False((await get.Handle(new GetDocumentByIdQuery(_docB), default)).IsSuccess);
        Assert.False((await versions.Handle(new GetDocumentVersionsQuery(_docB), default)).IsSuccess);
        Assert.True((await get.Handle(new GetDocumentByIdQuery(_docA), default)).IsSuccess);
    }

    [Fact]
    public async Task Reprocess_OtherTenantsFailedDocument_IsNotFound_AndStaysFailed()
    {
        var (db, _) = As(TenantA);
        var handler = new ReprocessDocumentCommandHandler(new EfRepository<Document>(db), new EfRepository<IngestJob>(db), new UnitOfWork(db), new FakeIngestSignal());

        var r = await handler.Handle(new ReprocessDocumentCommand(_failedB), default);

        Assert.Equal(TrashErrors.NotFound, r.Error);
        Assert.Equal(DocumentStatus.Failed, (await Raw(_failedB)).Status);
    }

    // --- Thùng rác ---

    [Fact]
    public async Task RequestTrash_OnOtherTenantsDocument_IsNotFound_AndLeavesItUntouched()
    {
        var (db, _) = As(TenantA);
        var handler = new RequestDocumentTrashCommandHandler(new EfRepository<Document>(db), new UnitOfWork(db), Clock);

        var r = await handler.Handle(new RequestDocumentTrashCommand(_docB, "xoá thử", "an"), default);

        Assert.Equal(TrashErrors.NotFound, r.Error);
        Assert.Null((await Raw(_docB)).TrashRequestedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecideTrash_OnOtherTenantsRequest_IsNotFound_EvenForApprover(bool approve)
    {
        var (db, _) = As(TenantA);
        var handler = new DecideDocumentTrashCommandHandler(new EfRepository<Document>(db), new EfRepository<IngestJob>(db), new UnitOfWork(db), Clock);

        var r = await handler.Handle(new DecideDocumentTrashCommand(_pendingB, approve, "an-quan-tri", CanApprove: true), default);

        Assert.Equal(TrashErrors.NotFound, r.Error);
        var doc = await Raw(_pendingB);
        Assert.False(doc.IsDeleted);
        Assert.NotNull(doc.TrashRequestedAt); // yêu cầu của tenant kia còn nguyên
    }

    [Fact]
    public async Task ListTrash_ShowsOnlyOwnTenantsPendingAndTrashed()
    {
        var (db, tenant) = As(TenantA);
        var handler = new ListTrashQueryHandler(new EfRepository<Document>(db), new DocumentTrashStore(db, tenant));

        var list = (await handler.Handle(new ListTrashQuery(CanApprove: true), default)).Value!;

        Assert.Equal([_pendingA], list.Pending.Select(i => i.Id));
        Assert.Equal([_trashedA], list.Trashed.Select(i => i.Id));
    }

    [Fact]
    public async Task Restore_OtherTenantsTrashedDocument_IsNotFound_AndStaysInTrash()
    {
        var (db, tenant) = As(TenantA);
        var handler = new RestoreDocumentCommandHandler(new DocumentTrashStore(db, tenant), new EfRepository<Document>(db), new UnitOfWork(db));

        var other = await handler.Handle(new RestoreDocumentCommand(_trashedB, CanApprove: true), default);
        var own = await handler.Handle(new RestoreDocumentCommand(_trashedA, CanApprove: true), default);

        Assert.Equal(TrashErrors.NotFound, other.Error);
        Assert.True((await Raw(_trashedB)).IsDeleted);
        Assert.True(own.IsSuccess);
    }

    [Fact]
    public async Task Purge_WritesAuditLogIntoEachDocumentsOwnTenant_NotTheDefaultTenant()
    {
        var (db, tenant) = As(0, system: true); // worker nền: thấy mọi tenant
        var audit = new AuditRecorder(new EfRepository<AuditLog>(db), new UnitOfWork(db), Clock);
        var handler = new PurgeExpiredTrashCommandHandler(new DocumentTrashStore(db, tenant), new InMemoryFileStore(), Clock, audit,
            NullLogger<PurgeExpiredTrashCommandHandler>.Instance, tenant);

        await handler.Handle(new PurgeExpiredTrashCommand(), default);

        var logs = await _db.New().AuditLogs.IgnoreQueryFilters().AsNoTracking().Where(l => l.Action == AuditActions.DocumentPurge).ToListAsync();
        Assert.Equal(2, logs.Count);
        var logA = Assert.Single(logs, l => l.TenantId == TenantA);
        var logB = Assert.Single(logs, l => l.TenantId == TenantB);
        Assert.Contains($"{_trashedA}", logA.DocumentIds);
        Assert.DoesNotContain($"{_trashedB}", logA.DocumentIds);
        Assert.Contains($"{_trashedB}", logB.DocumentIds);
        Assert.DoesNotContain($"{_trashedA}", logB.DocumentIds);
        Assert.DoesNotContain(logs, l => l.TenantId == Tenant.DefaultId);
    }

    // --- Nhật ký truy cập, phân quyền, nguồn nạp ---

    [Fact]
    public async Task ListAuditLogs_AdminSeesOnlyOwnTenantsLogs()
    {
        var (db, _) = As(TenantA);

        var page = (await new ListAuditLogsQueryHandler(new EfRepository<AuditLog>(db)).Handle(new ListAuditLogsQuery(), default)).Value!;

        Assert.Equal(["an"], page.Items.Select(l => l.UserKey));
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task ListAuditLogs_FilteringByOtherTenantsUser_ReturnsNothing()
    {
        var (db, _) = As(TenantA);

        var page = (await new ListAuditLogsQueryHandler(new EfRepository<AuditLog>(db)).Handle(new ListAuditLogsQuery(UserKey: "bao"), default)).Value!;

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task PrincipalEdges_ListAndReplace_OnlyTouchOwnTenant()
    {
        var (db, _) = As(TenantA);
        var edges = new EfRepository<PrincipalEdge>(db);

        var listed = (await new ListPrincipalEdgesQueryHandler(edges).Handle(new ListPrincipalEdgesQuery(), default)).Value!;
        var replaced = await new ReplacePrincipalEdgesCommandHandler(edges, new EfRepository<PrincipalNode>(db), new UnitOfWork(db))
            .Handle(new ReplacePrincipalEdgesCommand([new PrincipalEdgeDto("user:cuong", "group:a")], []), default);

        Assert.Equal(["user:an"], listed.Select(e => e.Child));
        Assert.True(replaced.IsSuccess);
        var all = await _db.New().PrincipalEdges.IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.Equal(["user:bao"], all.Where(e => e.TenantId == TenantB).Select(e => e.ChildPrincipal)); // cây của B còn nguyên
        Assert.Equal(["user:cuong"], all.Where(e => e.TenantId == TenantA).Select(e => e.ChildPrincipal));
    }

    [Fact]
    public async Task ListConnectors_AdminSeesOnlyOwnTenantsConnectors()
    {
        var (db, _) = As(TenantB);

        var list = (await new ListConnectorsQueryHandler(new EfRepository<Connector>(db)).Handle(new ListConnectorsQuery(), default)).Value!;

        Assert.Equal(["Manual B"], list.Select(c => c.Name));
    }

    public void Dispose() => _db.Dispose();
}
