using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;

namespace CleanArch.UnitTests.Documents;

public class UploadDocumentTests
{
    [Fact]
    public async Task Upload_CreatesPendingDocumentAndJob_AndSignalsWorker()
    {
        using var h = new IngestHarness();

        var r = await h.UploadText("Xin chào", "Quy chế.txt");

        Assert.True(r.IsSuccess);
        Assert.False(r.Value!.AlreadyExisted);
        var doc = await h.ReloadDocument(r.Value.DocumentId);
        Assert.Equal("Quy chế", doc.Title);
        Assert.Equal("text/plain", doc.MimeType);
        Assert.Equal(DocumentStatus.Pending, doc.Status);
        Assert.Equal(64, doc.ContentHash.Length);
        Assert.Equal(1, await h.CountJobs());
        Assert.Equal(1, h.Signal.Count);
    }

    [Fact]
    public async Task Upload_SameContentTwice_ReturnsExistingWithoutDuplicating()
    {
        using var h = new IngestHarness();

        var first = await h.UploadText("giống nhau", "a.txt");
        var second = await h.UploadText("giống nhau", "b.txt");

        Assert.True(second.Value!.AlreadyExisted);
        Assert.Equal(first.Value!.DocumentId, second.Value.DocumentId);
        Assert.Equal(1, await h.CountDocuments());
        Assert.Equal(1, await h.CountJobs());
    }

    [Fact]
    public async Task Upload_AfterFailure_RequeuesTheSameDocument()
    {
        using var h = new IngestHarness();
        var first = await h.UploadText("nội dung lỗi");
        var doc = await h.Documents.GetByIdAsync(first.Value!.DocumentId);
        doc!.Status = DocumentStatus.Failed;
        await h.Uow.SaveChangesAsync();

        var again = await h.UploadText("nội dung lỗi");

        Assert.Equal(DocumentStatus.Pending, again.Value!.Status);
        Assert.Equal(first.Value.DocumentId, again.Value.DocumentId);
        Assert.Equal(2, await h.CountJobs());
        Assert.Equal(1, await h.CountDocuments());
    }

    [Fact]
    public async Task Upload_UnknownConnector_Fails()
    {
        using var h = new IngestHarness();
        var r = await h.Upload().Handle(
            new UploadDocumentCommand("a.txt", new MemoryStream([1]), ConnectorId: 999), default);

        Assert.False(r.IsSuccess);
        Assert.Equal(0, await h.CountDocuments());
    }

    [Fact]
    public async Task Upload_EmptyFile_Fails()
    {
        using var h = new IngestHarness();
        var r = await h.UploadText("");
        Assert.False(r.IsSuccess);
        Assert.Equal(0, await h.CountDocuments());
    }

    private static Task<CleanArch.Application.Common.Result<CleanArch.Application.UseCases.Documents.DTOs.UploadDocumentResultDto>>
        UploadVersion(IngestHarness h, string content, string externalId = "HD-1") =>
        h.Upload().Handle(new UploadDocumentCommand("a.txt",
            new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)), ExternalId: externalId), default);

    [Fact]
    public async Task Upload_SameExternalIdWithDifferentContent_CreatesNewVersion_AndRetiresOldOne()
    {
        using var h = new IngestHarness();
        var v1 = await UploadVersion(h, "bản một");

        var v2 = await UploadVersion(h, "bản hai khác");

        Assert.True(v2.IsSuccess);
        Assert.False(v2.Value!.AlreadyExisted);
        Assert.Equal(2, v2.Value.Version);
        var old = await h.ReloadDocument(v1.Value!.DocumentId);
        var current = await h.ReloadDocument(v2.Value.DocumentId);
        Assert.False(old.IsCurrent);
        Assert.True(current.IsCurrent);
        Assert.Equal(old.Id, current.PreviousVersionId);
        Assert.Equal(2, await h.CountDocuments());
    }

    [Fact]
    public async Task NewVersion_ClosesPendingJobOfOldVersion_AndQueuesNewOne()
    {
        using var h = new IngestHarness();
        var v1 = await UploadVersion(h, "bản một");

        var v2 = await UploadVersion(h, "bản hai khác");

        var jobs = await h.Jobs.ListAsync();
        var oldJob = jobs.Single(j => j.DocumentId == v1.Value!.DocumentId);
        var newJob = jobs.Single(j => j.DocumentId == v2.Value!.DocumentId);
        Assert.Equal(IngestJobState.Failed, oldJob.State);
        Assert.Equal(IngestJobState.Pending, newJob.State);
    }

    [Fact]
    public async Task NewVersion_KeepsChunksOfOldVersion()
    {
        using var h = new IngestHarness();
        var v1 = await UploadVersion(h, "bản một");
        var jobId = (await h.Claim().Handle(new CleanArch.Application.UseCases.Documents.Commands.ClaimNextIngestJobCommand(), default)).Value!.Value;
        await h.Process().Handle(new CleanArch.Application.UseCases.Documents.Commands.ProcessIngestJobCommand(jobId), default);

        await UploadVersion(h, "bản hai khác");

        Assert.NotEmpty(await h.ReloadChunks(v1.Value!.DocumentId));
    }

    [Fact]
    public async Task Upload_SameContentAsCurrentVersion_DoesNotCreateAnotherVersion()
    {
        using var h = new IngestHarness();
        var v1 = await UploadVersion(h, "không đổi");

        var again = await UploadVersion(h, "không đổi");

        Assert.True(again.Value!.AlreadyExisted);
        Assert.Equal(v1.Value!.DocumentId, again.Value.DocumentId);
        Assert.Equal(1, again.Value.Version);
        Assert.Equal(1, await h.CountDocuments());
    }

    [Fact]
    public async Task Versions_FormAChain_AndRevertingToOldContentMakesNewVersion()
    {
        using var h = new IngestHarness();
        await UploadVersion(h, "một");
        await UploadVersion(h, "hai");

        var v3 = await UploadVersion(h, "một"); // quay lại nội dung bản 1

        Assert.False(v3.Value!.AlreadyExisted);
        Assert.Equal(3, v3.Value.Version);
        Assert.Equal(3, await h.CountDocuments());
        var current = await h.ReloadDocument(v3.Value.DocumentId);
        Assert.True(current.IsCurrent);
    }

    [Fact]
    public async Task DifferentExternalIds_AreIndependentDocuments()
    {
        using var h = new IngestHarness();
        var a = await UploadVersion(h, "nội dung a", "HD-1");
        var b = await UploadVersion(h, "nội dung b", "HD-2");

        Assert.Equal(1, a.Value!.Version);
        Assert.Equal(1, b.Value!.Version);
        Assert.Equal(2, await h.CountDocuments());
    }

    [Theory]
    [InlineData("virus.exe")]
    [InlineData("")]
    public void Validator_RejectsUnsupportedOrMissingFileName(string name)
    {
        var result = new UploadDocumentCommandValidator().Validate(new UploadDocumentCommand(name, new MemoryStream([1])));
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validator_AcceptsSupportedFile() =>
        Assert.True(new UploadDocumentCommandValidator().Validate(new UploadDocumentCommand("a.PDF", new MemoryStream([1]))).IsValid);

    [Fact]
    public async Task Upload_SameFileNameWithDifferentContent_BecomesNextVersion_NotOverwrite()
    {
        using var h = new IngestHarness();
        var v1 = await h.UploadText("bản một", "quy-che.txt");

        var v2 = await h.UploadText("bản hai khác", "Quy-Che.txt");
        var other = await h.UploadText("tài liệu khác hẳn", "khac.txt");

        Assert.Equal(2, v2.Value!.Version);
        Assert.False((await h.ReloadDocument(v1.Value!.DocumentId)).IsCurrent);
        Assert.Equal(1, other.Value!.Version);
        Assert.Equal(3, await h.CountDocuments());
    }
}
