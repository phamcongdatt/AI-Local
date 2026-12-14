namespace CleanArch.Application.Interfaces;

/// <summary>
/// Cổng DUY NHẤT để đọc chunk phục vụ tìm kiếm/hỏi đáp (FR-ACL-004). Cài đặt phải luôn lọc tại tầng truy vấn:
/// chỉ phiên bản hiện hành (IsCurrent), chưa xoá, và tài liệu có ACL giao với <c>principals</c>.
/// Không có principal thì không trả gì (deny by default).
/// </summary>
public interface IChunkSearch
{
    /// <summary>Tìm từ khoá (không phân biệt hoa/thường, bỏ dấu). Đoạn khớp nhiều từ xếp trước.</summary>
    Task<IReadOnlyList<ChunkHit>> KeywordSearchAsync(IReadOnlyCollection<string> principals,
        IReadOnlyList<string> terms, SearchFilter filter, int take, CancellationToken ct = default);

    /// <summary>Tìm ngữ nghĩa bằng cosine; chỉ trả đoạn có điểm &gt;= <paramref name="minScore"/>.</summary>
    Task<IReadOnlyList<ChunkHit>> VectorSearchAsync(IReadOnlyCollection<string> principals,
        float[] queryVector, SearchFilter filter, int take, float minScore, CancellationToken ct = default);
}
