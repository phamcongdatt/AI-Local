namespace CleanArch.Application.Interfaces;

/// <summary>
/// Bộ lọc tuỳ chọn khi tìm kiếm; <paramref name="From"/>/<paramref name="To"/> theo ngày tạo tài liệu (UTC).
/// <paramref name="AllDocuments"/>: chỉ controller được đặt từ danh tính admin đã xác thực, bỏ qua lọc ACL (vẫn chỉ phiên bản hiện hành, chưa xoá).
/// </summary>
public record SearchFilter(long? ConnectorId = null, string? MimeType = null, DateTime? From = null, DateTime? To = null,
    bool AllDocuments = false)
{
    public static SearchFilter None { get; } = new();
}
