using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Security;

/// <summary>Connector xoá tài liệu của chính nó (theo externalId) vào thùng rác ngay; không xoá vĩnh viễn, không chạm connector hay tenant khác.</summary>
public sealed class ConnectorTrashRequestTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;

    private readonly TestDb _db = new();
    private readonly long _connA, _connB;

    public ConnectorTrashRequestTests()
    {
        _db.Context.Tenants.AddRange(new Tenant { Id = TenantA, Code = "a", Name = "A" }, new Tenant { Id = TenantB, Code = "b", Name = "B" });
        _db.Context.Connectors.AddRange(
            new Connector { Name = "Rest A", Type = ConnectorType.Rest, TenantId = TenantA },
            new Connector { Name = "Rest B", Type = ConnectorType.Rest, TenantId = TenantB });
        _db.Context.SaveChanges();
        _connA = _db.Context.Connectors.Single(c => c.TenantId == TenantA).Id;
        _connB = _db.Context.Connectors.Single(c => c.TenantId == TenantB).Id;
    }

    private long Add(long connectorId, long tenantId, string externalId, bool current = true)
    {
        var d = new Document
        {
            ConnectorId = connectorId, TenantId = tenantId, Title = externalId, ExternalId = externalId, IsCurrent = current,
            ContentHash = (externalId + current).PadLeft(64, '0')[..64], FilePath = "x/" + externalId + current, MimeType = FileTypes.Text,
            Status = DocumentStatus.Done
        };
        _db.Context.Documents.Add(d);
        _db.Context.SaveChanges();
        return d.Id;
    }

    /// <summary>Chuyển đúng command nội bộ tới handler thật như khi chạy MediatR.</summary>
    private sealed class DirectSender(RequestDocumentTrashCommandHandler request, DecideDocumentTrashCommandHandler decide) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> r, CancellationToken ct = default) => r switch
        {
            RequestDocumentTrashCommand c => (Task<TResponse>)(object)request.Handle(c, ct),
            DecideDocumentTrashCommand c => (Task<TResponse>)(object)decide.Handle(c, ct),
            _ => throw new NotSupportedException()
        };
        public Task Send<TRequest>(TRequest r, CancellationToken ct = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object r, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> r, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object r, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private TrashDocumentByExternalIdCommandHandler HandlerAs(long tenantId)
    {
        var db = _db.New(new FakeTenantContext(tenantId));
        var docs = new EfRepository<Document>(db);
        var uow = new UnitOfWork(db);
        var sender = new DirectSender(
            new RequestDocumentTrashCommandHandler(docs, uow, TimeProvider.System),
            new DecideDocumentTrashCommandHandler(docs, new EfRepository<IngestJob>(db), uow, TimeProvider.System));
        return new(docs, sender);
    }

    private async Task<Document> Raw(long id) => await _db.New().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == id);

    [Fact]
    public async Task Trash_ByExternalId_PutsDocumentInTrashImmediately_AsConnector_For30Days()
    {
        var id = Add(_connA, TenantA, "hd-001");

        var r = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-001", "Hết hiệu lực"), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(id, r.Value);
        var doc = await Raw(id);
        Assert.True(doc.IsDeleted);
        Assert.False(doc.IsCurrent);
        Assert.Equal($"connector:{_connA}", doc.TrashedBy);
        Assert.Equal($"connector:{_connA}", doc.TrashRequestedBy);
        Assert.Equal("Hết hiệu lực", doc.TrashReason);
        Assert.InRange(doc.PurgeAt!.Value, DateTime.UtcNow.AddDays(29), DateTime.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Trash_UnknownExternalId_IsNotFound()
    {
        var r = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connA, "khong-co", "lý do"), default);

        Assert.Equal(TrashErrors.NotFound, r.Error);
    }

    [Fact]
    public async Task Trash_TakesAllVersionsOfTheChain()
    {
        var old = Add(_connA, TenantA, "hd-002", current: false);
        var current = Add(_connA, TenantA, "hd-002");

        var r = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-002", "lý do"), default);

        Assert.Equal(current, r.Value);
        Assert.True((await Raw(current)).IsDeleted);
        Assert.True((await Raw(old)).IsDeleted);
    }

    [Fact]
    public async Task Trash_WhenVaultUserAlreadyRequested_StillGoesToTrash()
    {
        var id = Add(_connA, TenantA, "hd-003");
        var db = _db.New(new FakeTenantContext(TenantA));
        await new RequestDocumentTrashCommandHandler(new EfRepository<Document>(db), new UnitOfWork(db), TimeProvider.System)
            .Handle(new RequestDocumentTrashCommand(id, "từ giao diện Vault", "an"), default);

        var r = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-003", "lý do"), default);

        Assert.True(r.IsSuccess);
        Assert.True((await Raw(id)).IsDeleted);
    }

    [Fact]
    public async Task Trash_SecondTime_IsNotFound_BecauseAlreadyInTrash()
    {
        Add(_connA, TenantA, "hd-004");
        var handler = HandlerAs(TenantA);
        await handler.Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-004", "lý do"), default);

        var again = await handler.Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-004", "lần nữa"), default);

        Assert.Equal(TrashErrors.NotFound, again.Error);
    }

    [Fact]
    public async Task Trash_CannotReachOtherConnectorsOrTenantsDocuments()
    {
        var other = Add(_connB, TenantB, "hd-005");

        var sameTenantWrongConnector = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connA, "hd-005", "lý do"), default);
        var crossTenantConnectorId = await HandlerAs(TenantA).Handle(new TrashDocumentByExternalIdCommand(_connB, "hd-005", "lý do"), default);

        Assert.Equal(TrashErrors.NotFound, sameTenantWrongConnector.Error);
        Assert.Equal(TrashErrors.NotFound, crossTenantConnectorId.Error);
        Assert.False((await Raw(other)).IsDeleted);
    }

    [Fact]
    public void Validator_RequiresExternalIdAndReason()
    {
        var v = new TrashDocumentByExternalIdCommandValidator();

        Assert.False(v.Validate(new TrashDocumentByExternalIdCommand(1, "", "lý do")).IsValid);
        Assert.False(v.Validate(new TrashDocumentByExternalIdCommand(1, "x", "")).IsValid);
        Assert.True(v.Validate(new TrashDocumentByExternalIdCommand(1, "x", "lý do")).IsValid);
    }

    public void Dispose() => _db.Dispose();
}
