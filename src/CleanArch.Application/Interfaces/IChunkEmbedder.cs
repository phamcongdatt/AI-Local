using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <summary>Tạo embedding cho các đoạn của một tài liệu (theo lô, có retry). Kết quả cùng thứ tự với <paramref name="chunks"/>.</summary>
public interface IChunkEmbedder
{
    Task<Result<IReadOnlyList<float[]>>> EmbedChunksAsync(
        string documentTitle, IReadOnlyList<TextChunk> chunks, CancellationToken ct = default);
}
