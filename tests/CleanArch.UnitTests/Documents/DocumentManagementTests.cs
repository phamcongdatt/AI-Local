using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;

namespace CleanArch.UnitTests.Documents;

public sealed class DocumentManagementTests : IDisposable
{
    private readonly IngestHarness _h = new();

    public void Dispose() => _h.Dispose();

    private DeleteDocumentCommandHandler Delete() => new(_h.Documents, _h.Chunks, _h.Jobs, _h.Uow);
    private ReprocessDocumentCommandHandler Reprocess() => new(_h.Documents, _h.Jobs, _h.Uow, _h.Signal);

    /// <summary>Nạp và xử lý xong một tài liệu (có chunk).</summary>
    private async Task<long> UploadProcessed(string content = "nội dung")
    {
        var jobId = await _h.UploadAndClaim(content);
        await _h.Process().Handle(new ProcessIngestJobCommand(jobId), default);
        return (await _h.Jobs.GetByIdAsync(jobId))!.DocumentId;
    }

    [Fact]
    public async Task Delete_SoftDeletesDocument_RemovesChunks_AndAllowsSameContentAgain()
    {
        var id = await UploadProcessed();
        Assert.NotEmpty(await _h.ReloadChunks(id));

        var r = await Delete().Handle(new DeleteDocumentCommand(id), default);

        Assert.True(r.IsSuccess);
        Assert.False(await _h.Documents.AnyAsync(d => d.Id == id));
        Assert.Empty(await _h.ReloadChunks(id));
        var again = await _h.UploadText("nội dung");
        Assert.False(again.Value!.AlreadyExisted);
    }

    [Fact]
    public async Task Delete_ClosesOpenJobs()
    {
        await _h.UploadText("chưa xử lý");
        var docId = (await _h.Documents.ListAsync(null, d => d.Id, d => d.Id, 0, 1)).Single();
        var jobId = (await _h.Jobs.ListAsync(j => j.DocumentId == docId, j => j.Id, j => j.Id, 0, 1)).Single();

        await Delete().Handle(new DeleteDocumentCommand(docId), default);

        Assert.Equal(IngestJobState.Failed, (await _h.ReloadJob(jobId)).State);
    }

    [Fact]
    public async Task Delete_UnknownDocument_IsNotFound()
    {
        var r = await Delete().Handle(new DeleteDocumentCommand(9999), default);

        Assert.Equal(DeleteDocumentCommandHandler.NotFound, r.Error);
    }

    [Fact]
    public async Task Reprocess_FailedDocument_BecomesPendingWithNewJob()
    {
        var id = await UploadProcessed();
        var doc = (await _h.Documents.GetByIdAsync(id))!;
        doc.Status = DocumentStatus.Failed;
        _h.Documents.Update(doc);
        await _h.Uow.SaveChangesAsync();
        var jobsBefore = await _h.CountJobs();

        var r = await Reprocess().Handle(new ReprocessDocumentCommand(id), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(DocumentStatus.Pending, (await _h.ReloadDocument(id)).Status);
        Assert.Equal(jobsBefore + 1, await _h.CountJobs());
    }

    [Fact]
    public async Task Reprocess_NonFailedDocument_IsRejected()
    {
        var id = await UploadProcessed();

        var r = await Reprocess().Handle(new ReprocessDocumentCommand(id), default);

        Assert.False(r.IsSuccess);
    }
}
