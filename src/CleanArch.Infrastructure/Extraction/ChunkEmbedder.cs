using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleanArch.Infrastructure.Extraction;

public class ChunkEmbedder(IEmbedder embedder, IOptions<AiOptions> options, ILogger<ChunkEmbedder> logger)
    : IChunkEmbedder
{
    public async Task<Result<IReadOnlyList<float[]>>> EmbedChunksAsync(
        string documentTitle, IReadOnlyList<TextChunk> chunks, CancellationToken ct = default)
    {
        var o = options.Value;

        // Tiêu đề đặt ở đầu để vector giữ ngữ cảnh tài liệu; Text lưu trong DB vẫn là bản gốc.
        var inputs = chunks.Select(c => $"{documentTitle}\n{c.Text}").ToArray();
        var vectors = new float[inputs.Length][];
        string? error = null;

        using var gate = new SemaphoreSlim(o.EmbeddingMaxParallel);
        var batches = inputs.Chunk(o.EmbeddingBatchSize).Select((batch, index) => (batch, start: index * o.EmbeddingBatchSize));

        await Task.WhenAll(batches.Select(async b =>
        {
            await gate.WaitAsync(ct);
            try
            {
                if (Volatile.Read(ref error) is not null) return; // lô khác đã lỗi → bỏ qua phần còn lại

                var result = await EmbedWithRetryAsync(b.batch, o, ct);
                if (!result.IsSuccess)
                {
                    Interlocked.CompareExchange(ref error, result.Error, null);
                    return;
                }
                for (var i = 0; i < b.batch.Length; i++)
                    vectors[b.start + i] = result.Value![i];
            }
            finally { gate.Release(); }
        }));

        return error is null
            ? Result<IReadOnlyList<float[]>>.Success(vectors)
            : Result<IReadOnlyList<float[]>>.Failure(error);
    }

    private async Task<Result<IReadOnlyList<float[]>>> EmbedWithRetryAsync(string[] batch, AiOptions o, CancellationToken ct)
    {
        Result<IReadOnlyList<float[]>> result = Result<IReadOnlyList<float[]>>.Failure("Chưa gọi embedding.");
        for (var attempt = 1; attempt <= o.EmbeddingMaxAttempts; attempt++)
        {
            result = await embedder.EmbedAsync(batch, ct);
            if (result.IsSuccess)
            {
                var wrong = result.Value!.Any(v => v.Length != o.EmbeddingDimensions);
                return wrong
                    ? Result<IReadOnlyList<float[]>>.Failure(
                        $"Model embedding trả vector sai số chiều (cần {o.EmbeddingDimensions}).")
                    : result;
            }

            logger.LogWarning("Embedding lô thất bại (lần {Attempt}/{Max}): {Error}", attempt, o.EmbeddingMaxAttempts, result.Error);
            if (attempt < o.EmbeddingMaxAttempts)
                await Task.Delay(TimeSpan.FromMilliseconds(o.EmbeddingRetryDelayMs * Math.Pow(2, attempt - 1)), ct);
        }
        return result;
    }
}
