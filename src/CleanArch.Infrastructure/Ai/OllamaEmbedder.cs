using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Ai;

public class OllamaEmbedder(IEmbeddingGenerator<string, Embedding<float>> generator, ILogger<OllamaEmbedder> logger)
    : IEmbedder
{
    public async Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        if (texts.Count == 0)
            return Result<IReadOnlyList<float[]>>.Success([]);

        try
        {
            var embeddings = await generator.GenerateAsync(texts, cancellationToken: ct);
            if (embeddings.Count != texts.Count)
                return Result<IReadOnlyList<float[]>>.Failure("Model trả về số vector không khớp số đoạn văn bản.");

            return Result<IReadOnlyList<float[]>>.Success(embeddings.Select(e => e.Vector.ToArray()).ToList());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Gọi embedding model thất bại");
            return Result<IReadOnlyList<float[]>>.Failure("Không gọi được embedding model.");
        }
    }
}
