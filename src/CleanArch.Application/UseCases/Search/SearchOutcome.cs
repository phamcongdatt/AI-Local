using CleanArch.Application.Interfaces;

namespace CleanArch.Application.UseCases.Search;

/// <param name="HasStrongEvidence">
/// Có bằng chứng mạnh rằng câu hỏi nhắm vào tài liệu (cosine cao hoặc khớp nhiều từ khoá).
/// Có thì không cần gọi model để phân loại xã giao/tài liệu.
/// </param>
public record SearchOutcome(IReadOnlyList<ChunkHit> Hits, bool HasStrongEvidence);
