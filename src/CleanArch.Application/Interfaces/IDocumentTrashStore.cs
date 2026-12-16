using System.Linq.Expressions;
using CleanArch.Domain.Entities;

namespace CleanArch.Application.Interfaces;

/// <summary>
/// Truy cập tài liệu trong thùng rác. Tài liệu trong thùng rác mang cờ IsDeleted nên repository thường không thấy;
/// cổng này là chỗ duy nhất đọc chúng và luôn giới hạn theo tenant hiện hành (trừ tiến trình nền ở chế độ hệ thống).
/// </summary>
public interface IDocumentTrashStore
{
    /// <summary>Tài liệu đã được duyệt vào thùng rác, có theo dõi thay đổi (sửa xong gọi IUnitOfWork.SaveChangesAsync).</summary>
    Task<List<Document>> FindTrashedAsync(Expression<Func<Document, bool>>? filter, CancellationToken ct = default);

    /// <summary>
    /// Xoá vĩnh viễn các tài liệu (kèm đoạn trích, ACL, job). Trả về đường dẫn file gốc không còn tài liệu nào
    /// (kể cả tài liệu tenant khác, bản cũ, thùng rác) dùng tới, để người gọi xoá khỏi kho file.
    /// </summary>
    Task<IReadOnlyList<string>> PurgeAsync(IReadOnlyCollection<Document> documents, CancellationToken ct = default);
}
