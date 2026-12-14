using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <summary>Sinh vector embedding cho văn bản. Cài đặt nằm ở Infrastructure/Ai.</summary>
public interface IEmbedder
{
    /// <summary>Embedding theo lô; kết quả cùng thứ tự với <paramref name="texts"/>.</summary>
    Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}
