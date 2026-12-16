using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;

namespace CleanArch.UnitTests.Documents;

public sealed class DocumentManagementTests : IDisposable
{
    private readonly IngestHarness _h = new();

    public void Dispose() => _h.Dispose();

    private ReprocessDocumentCommandHandler Reprocess() => new(_h.Documents, _h.Jobs, _h.Uow, _h.Signal);

    /// <summary>Nạp và xử lý xong một tài liệu (có chunk).</summary>
    private async Task<long> UploadProcessed(string content = "nội dung")
    {
        var jobId = await _h.UploadAndClaim(content);
        await _h.Process().Handle(new ProcessIngestJobCommand(jobId), default);
        return (await _h.Jobs.GetByIdAsync(jobId))!.DocumentId;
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
