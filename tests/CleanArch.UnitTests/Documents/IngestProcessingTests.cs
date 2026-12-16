using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Documents;

public class IngestProcessingTests
{
    [Fact]
    public async Task Process_Success_StoresChunksWithVectorsAndMarksDone()
    {
        using var h = new IngestHarness();
        var jobId = await h.UploadAndClaim();

        var r = await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.True(r.IsSuccess);
        var job = await h.ReloadJob(jobId);
        var doc = await h.ReloadDocument(job.DocumentId);
        var chunks = await h.ReloadChunks(doc.Id);
        Assert.Equal(IngestJobState.Done, job.State);
        Assert.Equal(DocumentStatus.Done, doc.Status);
        Assert.Equal(2, chunks.Count);
        Assert.Equal([1, 2], chunks.Select(c => c.PageNumber!.Value));
        Assert.All(chunks, c => Assert.Equal(1024 * sizeof(float), c.Embedding.Length));
    }

    [Fact]
    public async Task Reprocess_ReplacesChunks_InsteadOfDuplicating()
    {
        using var h = new IngestHarness();
        var jobId = await h.UploadAndClaim();
        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        // Giả lập chạy lại cùng job (ví dụ phục hồi sau sự cố).
        var job = await h.Jobs.GetByIdAsync(jobId);
        job!.State = IngestJobState.Processing;
        await h.Uow.SaveChangesAsync();
        var r = await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(2, (await h.ReloadChunks(job.DocumentId)).Count);
    }

    [Fact]
    public async Task Process_JobNotClaimed_IsRejectedAndUntouched()
    {
        using var h = new IngestHarness();
        await h.UploadText("x");
        var pending = (await h.Jobs.ListAsync()).Single();

        var r = await h.Process().Handle(new ProcessIngestJobCommand(pending.Id), default);

        Assert.False(r.IsSuccess);
        Assert.Equal(IngestJobState.Pending, (await h.ReloadJob(pending.Id)).State);
    }

    [Fact]
    public async Task Process_EmbeddingFails_FirstAttemptSchedulesRetryWithBackoff()
    {
        using var h = new IngestHarness();
        h.Embedder.Override = () => Result<IReadOnlyList<float[]>>.Failure("Ollama chết");
        var jobId = await h.UploadAndClaim();

        var r = await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.False(r.IsSuccess);
        var job = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Pending, job.State);
        Assert.Equal(1, job.Attempts);
        Assert.Equal(IngestHarness.Start + IngestPolicy.Backoff(1), job.NextAttemptAt);
        Assert.Equal(DocumentStatus.Pending, (await h.ReloadDocument(job.DocumentId)).Status);
        Assert.Empty(await h.ReloadChunks(job.DocumentId));
    }

    [Fact]
    public async Task Process_EmbeddingKeepsFailing_BecomesFailedAfterMaxAttempts()
    {
        using var h = new IngestHarness();
        h.Embedder.Override = () => Result<IReadOnlyList<float[]>>.Failure("Ollama chết");
        var jobId = await h.UploadAndClaim();

        for (var attempt = 1; attempt <= IngestPolicy.MaxAttempts; attempt++)
        {
            await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);
            if (attempt < IngestPolicy.MaxAttempts)
            {
                h.Clock.UtcNow += IngestPolicy.Backoff(attempt) + TimeSpan.FromSeconds(1);
                var claimed = await h.Claim().Handle(new ClaimNextIngestJobCommand(), default);
                Assert.Equal(jobId, claimed.Value);
            }
        }

        var job = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Failed, job.State);
        Assert.Equal(IngestPolicy.MaxAttempts, job.Attempts);
        Assert.Equal("Ollama chết", job.Error);
        Assert.Equal(DocumentStatus.Failed, (await h.ReloadDocument(job.DocumentId)).Status);
    }

    [Fact]
    public async Task Process_ExtractorFails_IsPermanentNoRetry()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Result<ExtractedContent>.Failure("File hỏng"));
        var jobId = await h.UploadAndClaim();

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        var job = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Failed, job.State);
        Assert.Equal("File hỏng", job.Error);
        Assert.Null(job.NextAttemptAt);
    }

    [Fact]
    public async Task Process_ScanWithoutText_FailsWithOcrMessage()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => Result<ExtractedContent>.Success(
            new ExtractedContent([new ExtractedPage(1, "", NeedsOcr: true)])));
        var jobId = await h.UploadAndClaim();

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        var job = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Failed, job.State);
        Assert.Contains("OCR", job.Error);
    }

    [Fact]
    public async Task Process_SourceFileMissing_FailsPermanently()
    {
        using var h = new IngestHarness();
        var jobId = await h.UploadAndClaim();
        var job = await h.ReloadJob(jobId);
        h.Files.Remove((await h.ReloadDocument(job.DocumentId)).FilePath);

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        var after = await h.ReloadJob(jobId);
        Assert.Equal(IngestJobState.Failed, after.State);
        Assert.Contains("file gốc", after.Error);
    }

    [Fact]
    public async Task Process_UnexpectedException_DoesNotLeakDetailsIntoJobError()
    {
        using var h = new IngestHarness();
        h.Extractor = new FakeExtractor(() => throw new InvalidOperationException("nội dung nhạy cảm: lương 1 tỷ"));
        var jobId = await h.UploadAndClaim();

        await h.Process().Handle(new ProcessIngestJobCommand(jobId), default);

        var job = await h.ReloadJob(jobId);
        Assert.DoesNotContain("nhạy cảm", job.Error);
        Assert.Equal(IngestJobState.Pending, job.State); // lỗi lạ được coi là tạm thời, thử lại
    }

    [Fact]
    public async Task Claim_TakesOldestDueJob_AndMarksProcessing()
    {
        using var h = new IngestHarness();
        var first = await h.UploadText("một");
        await h.UploadText("hai", "b.txt");

        var r = await h.Claim().Handle(new ClaimNextIngestJobCommand(), default);

        var job = await h.ReloadJob(r.Value!.Value);
        Assert.Equal(first.Value!.DocumentId, job.DocumentId);
        Assert.Equal(IngestJobState.Processing, job.State);
        Assert.Equal(1, job.Attempts);
        Assert.Equal(IngestHarness.Start, job.StartedAt);
        Assert.Equal(DocumentStatus.Processing, (await h.ReloadDocument(job.DocumentId)).Status);
    }

    [Fact]
    public async Task Claim_SkipsJobsWhoseRetryTimeHasNotCome_AndReturnsNullWhenEmpty()
    {
        using var h = new IngestHarness();
        await h.UploadText("chờ");
        var job = (await h.Jobs.ListAsync()).Single();
        var tracked = await h.Jobs.GetByIdAsync(job.Id);
        tracked!.NextAttemptAt = IngestHarness.Start.AddMinutes(5);
        await h.Uow.SaveChangesAsync();

        Assert.Null((await h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value);

        h.Clock.UtcNow = IngestHarness.Start.AddMinutes(6);
        Assert.NotNull((await h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value);
    }

    [Fact]
    public async Task Recover_RequeuesStaleJobs_FailsExhaustedOnes_LeavesFreshAlone()
    {
        using var h = new IngestHarness();
        var stale = await h.UploadAndClaim("cũ");
        await h.UploadText("hết lượt");
        await h.UploadText("mới");

        // job 2: kẹt và đã hết lượt thử; job 3: đang xử lý nhưng còn mới
        var jobs = await h.Jobs.ListAsync();
        var exhausted = await h.Jobs.GetByIdAsync(jobs[1].Id);
        exhausted!.State = IngestJobState.Processing;
        exhausted.Attempts = IngestPolicy.MaxAttempts;
        exhausted.StartedAt = IngestHarness.Start;
        var fresh = await h.Jobs.GetByIdAsync(jobs[2].Id);
        fresh!.State = IngestJobState.Processing;
        fresh.StartedAt = IngestHarness.Start + IngestPolicy.StaleAfter;
        await h.Uow.SaveChangesAsync();

        h.Clock.UtcNow = IngestHarness.Start + IngestPolicy.StaleAfter + TimeSpan.FromMinutes(1);
        var r = await h.Recover().Handle(new RecoverStaleIngestJobsCommand(), default);

        Assert.Equal(2, r.Value);
        Assert.Equal(IngestJobState.Pending, (await h.ReloadJob(stale)).State);
        Assert.Equal(IngestJobState.Failed, (await h.ReloadJob(exhausted.Id)).State);
        Assert.Equal(IngestJobState.Processing, (await h.ReloadJob(fresh.Id)).State);
    }

    [Fact]
    public async Task Process_DoesNotOverwriteChangesMadeConcurrentlyByAnotherRequest()
    {
        // Tái hiện lỗi thật: worker đang xử lý bản 1 thì có bản 2 được upload và hạ bản 1 xuống IsCurrent = false.
        // Nếu worker ghi đè toàn bộ cột sẽ đặt lại IsCurrent = true và vi phạm index duy nhất theo ExternalId.
        using var h = new IngestHarness();
        await h.Upload().Handle(new UploadDocumentCommand("a.txt", new MemoryStream("bản một"u8.ToArray()), ExternalId: "HD-1"), default);
        var jobId = (await h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value!.Value;
        var docId = (await h.ReloadJob(jobId)).DocumentId;

        // Việc "upload bản 2" xảy ra GIỮA lúc worker đã nạp document và lúc nó lưu kết quả (trong bước trích text).
        h.Extractor = new FakeExtractor(() =>
        {
            using var other = h.NewContext();
            var old = other.Documents.Find(docId)!;
            old.IsCurrent = false;
            other.Documents.Add(new Document
            {
                ConnectorId = old.ConnectorId, ExternalId = "HD-1", Title = "v2", ContentHash = new string('b', 64),
                FilePath = "x/y/z", MimeType = "text/plain", Version = 2, PreviousVersionId = old.Id
            });
            other.SaveChanges();
            return Result<ExtractedContent>.Success(new ExtractedContent([new ExtractedPage(1, "Nội dung bản một.")]));
        });
        var handler = h.Process();

        var r = await handler.Handle(new ProcessIngestJobCommand(jobId), default);

        Assert.True(r.IsSuccess, r.Error);
        var doc = await h.ReloadDocument(docId);
        Assert.False(doc.IsCurrent);
        Assert.Equal(DocumentStatus.Done, doc.Status);
    }
}
