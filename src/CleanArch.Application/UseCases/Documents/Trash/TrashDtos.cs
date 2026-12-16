namespace CleanArch.Application.UseCases.Documents.Trash;

/// <param name="TrashedAt">null = mới chỉ có yêu cầu, chưa được duyệt.</param>
public record TrashItemDto(
    long Id, string Title, int Version, int VersionCount, string? RequestedBy, DateTime? RequestedAt, string? Reason,
    string? TrashedBy, DateTime? TrashedAt, DateTime? PurgeAt);

/// <param name="Pending">Yêu cầu xoá đang chờ duyệt (tài liệu vẫn đang dùng).</param>
/// <param name="Trashed">Tài liệu đã vào thùng rác, mỗi chuỗi phiên bản một dòng.</param>
public record TrashListDto(IReadOnlyList<TrashItemDto> Pending, IReadOnlyList<TrashItemDto> Trashed);
