using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Documents;

public class IngestOcrTests
{
    private static Result<ExtractedContent> Pages(params ExtractedPage[] pages) =>
        Result<ExtractedContent>.Success(new ExtractedContent(pages));

    [Fact]
    public async Task ScannedPages_AreOcrd_AndConfidenceIsStoredOnChunks()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Pages(new ExtractedPage(1, "", NeedsOcr: true)));
        h.Ocr.Handler = pages => Result<IReadOnlyList<ExtractedPage>>.Success(
            pages.Select(n => new ExtractedPage(n, "Giá thuê 65.000.000 đồng mỗi tháng.", false, 0.91)).ToList());
        var jobId = await h.UploadAndClaim();

        var r = await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.True(r.IsSuccess);
        var job = await h.ReloadJob(jobId);
        var chunks = await h.ReloadChunks(job.DocumentId);
        Assert.Equal([1], h.Ocr.LastRequestedPages);
        Assert.Contains("65.000.000", chunks.Single().Text);
        Assert.Equal(0.91, chunks.Single().OcrConfidence);
    }

    [Fact]
    public async Task MixedDocument_OnlyScannedPagesAreSentToOcr_TextPagesKeepTheirText()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Pages(
            new ExtractedPage(1, "Trang có text layer."),
            new ExtractedPage(2, "", NeedsOcr: true),
            new ExtractedPage(3, "Trang ba có text.")));
        h.Ocr.Handler = pages => Result<IReadOnlyList<ExtractedPage>>.Success(
            pages.Select(n => new ExtractedPage(n, "Nội dung quét trang hai.", false, 0.8)).ToList());
        var jobId = await h.UploadAndClaim();

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.Equal([2], h.Ocr.LastRequestedPages);
        var chunks = await h.ReloadChunks((await h.ReloadJob(jobId)).DocumentId);
        Assert.Equal([1, 2, 3], chunks.Select(c => c.PageNumber!.Value));
        Assert.Null(chunks[0].OcrConfidence);
        Assert.Equal(0.8, chunks[1].OcrConfidence);
        Assert.Contains("Nội dung quét", chunks[1].Text);
    }

    [Fact]
    public async Task OcrUnavailable_MixedDocumentStillIngestsTextPages()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Pages(
            new ExtractedPage(1, "Trang có text."), new ExtractedPage(2, "", NeedsOcr: true)));
        var jobId = await h.UploadAndClaim(); // h.Ocr.Handler = null → OCR trả Failure

        var r = await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.True(r.IsSuccess);
        Assert.Equal([1], (await h.ReloadChunks((await h.ReloadJob(jobId)).DocumentId)).Select(c => c.PageNumber!.Value));
    }

    [Fact]
    public async Task OcrUnavailable_ScanOnlyDocumentFailsWithOcrMessage()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Pages(new ExtractedPage(1, "", NeedsOcr: true)));
        var jobId = await h.UploadAndClaim();

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        var job = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Failed, job.State);
        Assert.Contains("OCR", job.Error);
    }
}
