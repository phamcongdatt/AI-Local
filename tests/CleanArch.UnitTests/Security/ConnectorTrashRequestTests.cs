using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Security;

/// <summary>Connector chỉ được đề nghị xoá tài liệu của chính nó (theo externalId); không tự duyệt, không chạm tenant khác.</summary>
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

    /// <summary>Gửi lại đúng command nội bộ như handler thật: ISender thật cho RequestDocumentTrashCommand.</summary>
    private sealed class DirectSender(RequestDocumentTrashCommandHandler inner) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default) =>
            request is RequestDocumentTrashCommand c ? (Task<TResponse>)(object)inner.Handle(c, ct) : throw new NotSupportedException();
        public Task Send<TRequest>(TRequest request, CancellationToken ct = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken ct = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private RequestDocumentTrashByExternalIdCommandHandler HandlerAs(long tenantId)
    {
        var db = _db.New(new FakeTenantContext(tenantId));
        var docs = new EfRepository<Document>(db);
        return new(docs, new DirectSender(new RequestDocumentTrashCommandHandler(docs, new UnitOfWork(db), TimeProvider.System)));
    }

    private async Task<Document> Raw(long id) => await _db.New().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == id);

    [Fact]
    public async Task Request_ByExternalId_MarksCurrentVersionPending_AsConnector_AndDoesNotDelete()
    {
        var id = Add(_connA, TenantA, "hd-001");

        var r = await HandlerAs(TenantA).Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "hd-001", "Hết hiệu lực"), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(id, r.Value);
        var doc = await Raw(id);
        Assert.Equal($"connector:{_connA}", doc.TrashRequestedBy);
        Assert.Equal("Hết hiệu lực", doc.TrashReason);
        Assert.False(doc.IsDeleted);
        Assert.Null(doc.TrashedAt);
    }

    [Fact]
    public async Task Request_UnknownExternalId_IsNotFound()
    {
        var r = await HandlerAs(TenantA).Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "khong-co", "lý do"), default);

        Assert.Equal(TrashErrors.NotFound, r.Error);
    }

    [Fact]
    public async Task Request_UsesCurrentVersion_NotOldOnes()
    {
        Add(_connA, TenantA, "hd-002", current: false);
        var current = Add(_connA, TenantA, "hd-002");

        var r = await HandlerAs(TenantA).Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "hd-002", "lý do"), default);

        Assert.Equal(current, r.Value);
    }

    [Fact]
    public async Task Request_SecondTime_IsRejected_AsAlreadyRequested()
    {
        Add(_connA, TenantA, "hd-003");
        var handler = HandlerAs(TenantA);
        await handler.Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "hd-003", "lý do"), default);

        var again = await handler.Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "hd-003", "lần nữa"), default);

        Assert.Equal(TrashErrors.AlreadyRequested, again.Error);
    }

    [Fact]
    public async Task Request_CannotReachOtherConnectorsOrTenantsDocuments()
    {
        var other = Add(_connB, TenantB, "hd-004");

        var sameTenantWrongConnector = await HandlerAs(TenantA).Handle(new RequestDocumentTrashByExternalIdCommand(_connA, "hd-004", "lý do"), default);
        var crossTenantConnectorId = await HandlerAs(TenantA).Handle(new RequestDocumentTrashByExternalIdCommand(_connB, "hd-004", "lý do"), default);

        Assert.Equal(TrashErrors.NotFound, sameTenantWrongConnector.Error);
        Assert.Equal(TrashErrors.NotFound, crossTenantConnectorId.Error);
        Assert.Null((await Raw(other)).TrashRequestedAt);
    }

    [Fact]
    public void Validator_RequiresExternalIdAndReason()
    {
        var v = new RequestDocumentTrashByExternalIdCommandValidator();

        Assert.False(v.Validate(new RequestDocumentTrashByExternalIdCommand(1, "", "lý do")).IsValid);
        Assert.False(v.Validate(new RequestDocumentTrashByExternalIdCommand(1, "x", "")).IsValid);
        Assert.True(v.Validate(new RequestDocumentTrashByExternalIdCommand(1, "x", "lý do")).IsValid);
    }

    public void Dispose() => _db.Dispose();
}
