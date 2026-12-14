using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <summary>Xử lý một job đã được claim: trích text → chunk → embedding → lưu. Trả số chunk đã lưu.</summary>
public record ProcessIngestJobCommand(long JobId) : IRequest<Result<int>>;

public class ProcessIngestJobCommandHandler(
    IRepository<IngestJob> jobs,
    IRepository<Document> documents,
    IRepository<DocumentChunk> chunks,
    IUnitOfWork uow,
    IFileStore files,
    IEnumerable<IContentExtractor> extractors,
    IChunker chunker,
    IChunkEmbedder embedder,
    IOcrService ocr,
    TimeProvider clock,
    ILogger<ProcessIngestJobCommandHandler> logger) : IRequestHandler<ProcessIngestJobCommand, Result<int>>
{
    /// <summary>Số chunk ghi mỗi lần SaveChanges, tránh giữ transaction quá lớn.</summary>
    private const int SaveBatchSize = 200;

    private sealed record Outcome(
        IReadOnlyList<TextChunk>? Chunks, IReadOnlyList<float[]>? Vectors, string? Error, bool Retryable)
    {
        public static Outcome Done(IReadOnlyList<TextChunk> c, IReadOnlyList<float[]> v) => new(c, v, null, false);
        public static Outcome Retry(string error) => new(null, null, error, true);
        public static Outcome Permanent(string error) => new(null, null, error, false);
    }

    public async Task<Result<int>> Handle(ProcessIngestJobCommand request, CancellationToken ct)
    {
        var job = await jobs.GetByIdAsync(request.JobId, ct);
        if (job is null) return Result<int>.Failure("Không tìm thấy job.");
        if (job.State != IngestJobState.Processing) return Result<int>.Failure("Job chưa được claim hoặc đã xử lý xong.");

        var document = await documents.GetByIdAsync(job.DocumentId, ct);
        if (document is null)
        {
            ApplyFailure(job, null, Outcome.Permanent("Tài liệu không tồn tại."));
            await uow.SaveChangesAsync(ct);
            return Result<int>.Failure(job.Error!);
        }

        Outcome outcome;
        try
        {
            outcome = await RunPipelineAsync(document, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Không đưa nội dung exception (có thể chứa dữ liệu tài liệu) vào Error của job.
            logger.LogError(ex, "Lỗi không xác định khi xử lý job {JobId}", job.Id);
            outcome = Outcome.Retry("Lỗi không xác định khi xử lý tài liệu.");
        }

        if (outcome.Chunks is null)
        {
            ApplyFailure(job, document, outcome);
            await uow.SaveChangesAsync(ct);
            logger.LogWarning("Job {JobId} thất bại ({State}): {Error}", job.Id, job.State, job.Error);
            return Result<int>.Failure(outcome.Error!);
        }

        await SaveAsync(job, document, outcome.Chunks, outcome.Vectors!, ct);
        logger.LogInformation("Job {JobId} xong: {Count} đoạn", job.Id, outcome.Chunks.Count);
        return Result<int>.Success(outcome.Chunks.Count);
    }

    private async Task<Outcome> RunPipelineAsync(Document document, CancellationToken ct)
    {
        var extractor = extractors.FirstOrDefault(e => e.CanHandle(document.MimeType));
        if (extractor is null) return Outcome.Permanent($"Không hỗ trợ loại file {document.MimeType}.");

        Result<ExtractedContent> extracted;
        try
        {
            await using var stream = await files.OpenReadAsync(document.FilePath, ct);
            extracted = await extractor.ExtractAsync(stream, ct);
        }
        catch (FileNotFoundException)
        {
            return Outcome.Permanent("Không tìm thấy file gốc trong kho.");
        }
        if (!extracted.IsSuccess) return Outcome.Permanent(extracted.Error!);

        var pages = await OcrScannedPagesAsync(document, extracted.Value!.Pages, ct);
        var textChunks = chunker.Chunk(pages);
        if (textChunks.Count == 0)
            return Outcome.Permanent(pages.Any(p => p.NeedsOcr)
                ? "Tài liệu là bản scan, cần OCR để lấy text."
                : "Tài liệu không có nội dung văn bản.");

        var embedded = await embedder.EmbedChunksAsync(document.Title, textChunks, ct);
        return embedded.IsSuccess ? Outcome.Done(textChunks, embedded.Value!) : Outcome.Retry(embedded.Error!);
    }

    /// <summary>OCR các trang không có text layer; trang nào OCR được thì thay bằng bản có text, lỗi OCR thì giữ nguyên (bỏ qua trang đó).</summary>
    private async Task<IReadOnlyList<ExtractedPage>> OcrScannedPagesAsync(
        Document document, IReadOnlyList<ExtractedPage> pages, CancellationToken ct)
    {
        var scanned = pages.Where(p => p.NeedsOcr && p.PageNumber is not null).Select(p => p.PageNumber!.Value).ToList();
        if (scanned.Count == 0) return pages;

        Result<IReadOnlyList<ExtractedPage>> ocrResult;
        try
        {
            await using var stream = await files.OpenReadAsync(document.FilePath, ct);
            ocrResult = await ocr.RecognizeAsync(stream, document.MimeType, scanned, ct);
        }
        catch (FileNotFoundException)
        {
            return pages;
        }

        if (!ocrResult.IsSuccess)
        {
            logger.LogWarning("OCR không chạy được cho tài liệu {DocumentId}: {Error}", document.Id, ocrResult.Error);
            return pages;
        }

        var recognized = ocrResult.Value!.ToDictionary(p => p.PageNumber!.Value);
        return pages.Select(p => p.PageNumber is { } n && recognized.TryGetValue(n, out var r) ? r : p).ToList();
    }

    private Task SaveAsync(IngestJob job, Document document,
        IReadOnlyList<TextChunk> textChunks, IReadOnlyList<float[]> vectors, CancellationToken ct) =>
        // Xử lý lại = thay toàn bộ chunk cũ trong cùng transaction nên không bị nhân đôi hay dở dang.
        uow.ExecuteInTransactionAsync(async token =>
        {
            await chunks.DeleteWhereAsync(c => c.DocumentId == document.Id, token);

            for (var offset = 0; offset < textChunks.Count; offset += SaveBatchSize)
            {
                var batch = Enumerable.Range(offset, Math.Min(SaveBatchSize, textChunks.Count - offset))
                    .Select(i => new DocumentChunk
                    {
                        DocumentId = document.Id,
                        Ordinal = textChunks[i].Ordinal,
                        PageNumber = textChunks[i].PageNumber,
                        Text = textChunks[i].Text,
                        OcrConfidence = textChunks[i].OcrConfidence,
                        Embedding = EmbeddingCodec.ToBytes(vectors[i])
                    });
                await chunks.AddRangeAsync(batch, token);
                await uow.SaveChangesAsync(token);
            }

            document.Status = DocumentStatus.Done;
            job.State = IngestJobState.Done;
            job.Error = null;
            job.StartedAt = null;
            documents.Update(document);
            jobs.Update(job);
            await uow.SaveChangesAsync(token);
        }, ct);

    private void ApplyFailure(IngestJob job, Document? document, Outcome outcome)
    {
        var willRetry = outcome.Retryable && job.Attempts < IngestPolicy.MaxAttempts;
        job.State = willRetry ? IngestJobState.Pending : IngestJobState.Failed;
        job.NextAttemptAt = willRetry ? clock.GetUtcNow().UtcDateTime + IngestPolicy.Backoff(job.Attempts) : null;
        job.StartedAt = null;
        job.Error = outcome.Error is { Length: > IngestPolicy.MaxErrorLength }
            ? outcome.Error[..IngestPolicy.MaxErrorLength]
            : outcome.Error;
        jobs.Update(job);

        if (document is null) return;
        document.Status = willRetry ? DocumentStatus.Pending : DocumentStatus.Failed;
        documents.Update(document);
    }
}
