using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Domain.Entities;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Documents;

public class GetDocumentTests
{
    private static GetDocumentByIdQueryHandler Query(IngestHarness h) => new(h.Documents, h.Chunks, h.Jobs);

    [Fact]
    public async Task Get_ReportsStatusChunkCount_AndLatestJobError()
    {
        using var h = new IngestHarness();
        h.Embedder.Override = () => CleanArch.Application.Common.Result<IReadOnlyList<float[]>>.Failure("lần một lỗi");
        var jobId = await h.UploadAndClaim();
        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default); // thất bại tạm → Pending

        // Chạy lại thành công bằng job mới nhất.
        h.Embedder.Override = null;
        h.Clock.UtcNow += TimeSpan.FromHours(1);
        var claimed = await h.Claim().Handle(new ClaimNextIngestJobCommand(), default);
        await h.Process().Handle(new ProcessIngestJobCommand(claimed.Value!.Value), default);

        var docId = (await h.ReloadJob(jobId)).DocumentId;
        var r = await Query(h).Handle(new GetDocumentByIdQuery(docId), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(DocumentStatus.Done, r.Value!.Status);
        Assert.Equal(2, r.Value.ChunkCount);
        Assert.Equal(0, r.Value.LowConfidenceChunkCount);
        Assert.Null(r.Value.Error);
    }

    [Fact]
    public async Task Get_UnknownId_Fails()
    {
        using var h = new IngestHarness();
        Assert.False((await Query(h).Handle(new GetDocumentByIdQuery(999), default)).IsSuccess);
    }
}
