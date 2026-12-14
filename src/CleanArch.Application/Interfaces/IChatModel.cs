using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <summary>Model chat/sinh câu trả lời. Cài đặt nằm ở Infrastructure/Ai.</summary>
public interface IChatModel
{
    Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default);

    /// <summary>Trả token theo luồng (dùng cho SSE); huỷ bằng <paramref name="ct"/>.</summary>
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default);
}
