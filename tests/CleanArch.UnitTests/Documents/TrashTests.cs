using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Documents;

public sealed class TrashTests : IDisposable
{
    private readonly IngestHarness _h = new();

    public void Dispose() => _h.Dispose();

    private RequestDocumentTrashCommandHandler Request() => new(_h.Documents, _h.Uow, _h.Clock);
    private DecideDocumentTrashCommandHandler Decide() => new(_h.Documents, _h.Jobs, _h.Uow, _h.Clock);
    private RestoreDocumentCommandHandler Restore() => new(_h.Trash, _h.Documents, _h.Uow);
    private ListTrashQueryHandler List() => new(_h.Documents, _h.Trash);
    private PurgeExpiredTrashCommandHandler Purge()
    {
        var ctx = _h.NewContext();
        var audit = new AuditRecorder(new EfRepository<AuditLog>(ctx), new UnitOfWork(ctx), _h.Clock);
        return new(_h.Trash, _h.Files, _h.Clock, audit, NullLogger<PurgeExpiredTrashCommandHandler>.Instance);
    }

    private async Task<long> UploadProcessed(string content, string name = "a.txt")
    {
        await _h.Upload().Handle(new UploadDocumentCommand(name, new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content))), default);
        var jobId = (await _h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value!.Value;
        await _h.Process().Handle(new ProcessIngestJobCommand(jobId), default);
        return (await _h.Jobs.GetByIdAsync(jobId))!.DocumentId;
    }

    private async Task<Document> Raw(long id) =>
        await _h.NewContext().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == id);

    private async Task<bool> Exists(long id) => await _h.NewContext().Documents.IgnoreQueryFilters().AnyAsync(d => d.Id == id);

    private async Task<long> RequestAndApprove(long id, string requester = "an", string approver = "binh")
    {
        await Request().Handle(new RequestDocumentTrashCommand(id, "Hết hiệu lực", requester), default);
        await Decide().Handle(new DecideDocumentTrashCommand(id, true, approver, true), default);
        return id;
    }

    [Fact]
    public async Task Request_KeepsDocumentUsable_UntilApproved()
    {
        var id = await UploadProcessed("nội dung");

        var r = await Request().Handle(new RequestDocumentTrashCommand(id, "Hết hiệu lực", "an"), default);

        Assert.True(r.IsSuccess);
        Assert.True(await _h.Documents.AnyAsync(d => d.Id == id));
        var doc = await Raw(id);
        Assert.Equal("an", doc.TrashRequestedBy);
        Assert.Equal("Hết hiệu lực", doc.TrashReason);
        Assert.Null(doc.TrashedAt);
        Assert.NotEmpty(await _h.ReloadChunks(id));

        var again = await Request().Handle(new RequestDocumentTrashCommand(id, "lần nữa", "an"), default);
        Assert.Equal(TrashErrors.AlreadyRequested, again.Error);
    }

    [Fact]
    public async Task Approve_MovesWholeVersionChainToTrash_KeepsChunks_AndSetsPurgeIn30Days()
    {
        var v1 = await UploadProcessed("bản một");
        var v2 = await UploadProcessed("bản hai khác");
        await Request().Handle(new RequestDocumentTrashCommand(v2, "Thay bằng tài liệu khác", "an"), default);

        var r = await Decide().Handle(new DecideDocumentTrashCommand(v2, true, "binh", true), default);

        Assert.True(r.IsSuccess);
        Assert.False(await _h.Documents.AnyAsync(d => d.Id == v1 || d.Id == v2));
        foreach (var id in new[] { v1, v2 })
        {
            var doc = await Raw(id);
            Assert.True(doc.IsDeleted);
            Assert.False(doc.IsCurrent);
            Assert.Equal("binh", doc.TrashedBy);
            Assert.Equal(_h.Clock.UtcNow.AddDays(30), doc.PurgeAt);
            Assert.NotEmpty(await _h.ReloadChunks(id));
        }
    }

    [Fact]
    public async Task Approve_RequiresAnotherPersonWithApprovalRight()
    {
        var id = await UploadProcessed("nội dung");
        await Request().Handle(new RequestDocumentTrashCommand(id, "lý do", "an"), default);

        var self = await Decide().Handle(new DecideDocumentTrashCommand(id, true, "an", true), default);
        var noRight = await Decide().Handle(new DecideDocumentTrashCommand(id, true, "binh", false), default);

        Assert.Equal(TrashErrors.SelfApproval, self.Error);
        Assert.Equal(TrashErrors.Forbidden, noRight.Error);
        Assert.True(await _h.Documents.AnyAsync(d => d.Id == id));
    }

    [Fact]
    public async Task Reject_ClearsRequest_AndRequesterMayWithdrawOwnRequest()
    {
        var id = await UploadProcessed("nội dung");
        await Request().Handle(new RequestDocumentTrashCommand(id, "lý do", "an"), default);

        var withdraw = await Decide().Handle(new DecideDocumentTrashCommand(id, false, "an", false), default);

        Assert.True(withdraw.IsSuccess);
        Assert.Null((await Raw(id)).TrashRequestedAt);
        var none = await Decide().Handle(new DecideDocumentTrashCommand(id, true, "binh", true), default);
        Assert.Equal(TrashErrors.NoRequest, none.Error);
    }

    [Fact]
    public async Task Restore_BringsBackChain_LatestVersionIsCurrent_OnlyForApprovers()
    {
        var v1 = await UploadProcessed("bản một");
        var v2 = await UploadProcessed("bản hai khác");
        await RequestAndApprove(v2);

        var denied = await Restore().Handle(new RestoreDocumentCommand(v2, false), default);
        Assert.Equal(TrashErrors.Forbidden, denied.Error);

        var r = await Restore().Handle(new RestoreDocumentCommand(v2, true), default);

        Assert.True(r.IsSuccess);
        Assert.False((await Raw(v1)).IsCurrent);
        var latest = await Raw(v2);
        Assert.True(latest.IsCurrent);
        Assert.False(latest.IsDeleted);
        Assert.Null(latest.PurgeAt);
        Assert.True(await _h.Documents.AnyAsync(d => d.Id == v2 && d.IsCurrent));
    }

    [Fact]
    public async Task Restore_IsRefused_WhenSameNameWasUploadedMeanwhile()
    {
        var old = await UploadProcessed("nội dung cũ");
        await RequestAndApprove(old);
        await UploadProcessed("nội dung mới hoàn toàn");

        var r = await Restore().Handle(new RestoreDocumentCommand(old, true), default);

        Assert.Equal(TrashErrors.NameTaken, r.Error);
        Assert.True((await Raw(old)).IsDeleted);
    }

    [Fact]
    public async Task List_IsOnlyForApprovers_AndShowsPendingAndTrashed()
    {
        var pending = await UploadProcessed("đang chờ", "cho.txt");
        var trashed = await UploadProcessed("đã xoá", "xoa.txt");
        await Request().Handle(new RequestDocumentTrashCommand(pending, "lý do", "an"), default);
        await RequestAndApprove(trashed);

        Assert.Equal(TrashErrors.Forbidden, (await List().Handle(new ListTrashQuery(false), default)).Error);

        var list = (await List().Handle(new ListTrashQuery(true), default)).Value!;
        Assert.Equal([pending], list.Pending.Select(i => i.Id));
        Assert.Equal([trashed], list.Trashed.Select(i => i.Id));
        Assert.Equal("lý do", list.Pending[0].Reason);
    }

    [Fact]
    public async Task Purge_DeletesOnlyExpired_WithChunksAndUnusedFile()
    {
        var expired = await UploadProcessed("hết hạn", "het.txt");
        var recent = await UploadProcessed("còn hạn", "con.txt");
        await RequestAndApprove(expired);
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddDays(20);
        await RequestAndApprove(recent);
        var expiredPath = (await Raw(expired)).FilePath;
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddDays(11); // tổng 31 ngày: chỉ tài liệu đầu quá hạn

        var r = await Purge().Handle(new PurgeExpiredTrashCommand(), default);

        Assert.Equal(1, r.Value);
        Assert.False(await Exists(expired));
        Assert.Empty(await _h.ReloadChunks(expired));
        Assert.False(_h.Files.Contains(expiredPath));
        Assert.True(await Exists(recent));
        Assert.NotEmpty(await _h.ReloadChunks(recent));
    }

    [Fact]
    public async Task Purge_WritesAuditLog_WithSystemUserAndDocumentIds()
    {
        var id = await UploadProcessed("hết hạn", "het.txt");
        await RequestAndApprove(id);
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddDays(31);

        await Purge().Handle(new PurgeExpiredTrashCommand(), default);

        var log = await _h.NewContext().Set<AuditLog>().IgnoreQueryFilters().SingleAsync(l => l.Action == AuditActions.DocumentPurge);
        Assert.Equal(PurgeExpiredTrashCommandHandler.SystemUser, log.UserKey);
        Assert.Equal(id.ToString(), log.DocumentIds);
        Assert.Contains("het", log.Query);
    }

    [Fact]
    public async Task Purge_NothingExpired_WritesNoAuditLog()
    {
        var id = await UploadProcessed("còn hạn", "con.txt");
        await RequestAndApprove(id);

        await Purge().Handle(new PurgeExpiredTrashCommand(), default);

        Assert.False(await _h.NewContext().Set<AuditLog>().IgnoreQueryFilters().AnyAsync(l => l.Action == AuditActions.DocumentPurge));
    }

    [Fact]
    public async Task Purge_KeepsFile_WhileAnotherDocumentStillUsesIt()
    {
        var first = await UploadProcessed("nội dung giống nhau", "mot.txt");
        var path = (await Raw(first)).FilePath;
        await RequestAndApprove(first);
        // Cùng nội dung được tải lên lại sau khi bản đầu vào thùng rác: hai tài liệu dùng chung một file trong kho.
        var second = await UploadProcessed("nội dung giống nhau", "hai.txt");
        Assert.Equal(path, (await Raw(second)).FilePath);
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddDays(31);

        await Purge().Handle(new PurgeExpiredTrashCommand(), default);

        Assert.False(await Exists(first));
        Assert.True(await Exists(second));
        Assert.True(_h.Files.Contains(path));
    }
}
