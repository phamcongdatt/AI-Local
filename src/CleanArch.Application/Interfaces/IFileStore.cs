namespace CleanArch.Application.Interfaces;

/// <param name="Hash">SHA-256 hex (chữ thường, 64 ký tự) của nội dung.</param>
/// <param name="Path">Đường dẫn tương đối trong kho, lưu vào Document.FilePath.</param>
/// <param name="AlreadyExisted">true nếu file cùng hash đã có sẵn (không ghi lại).</param>
public record StoredFile(string Hash, string Path, long Size, bool AlreadyExisted);

/// <summary>Kho file gốc theo nội dung (content-addressed). Có thể thay backend bằng MinIO/S3.</summary>
public interface IFileStore
{
    Task<StoredFile> SaveAsync(Stream content, CancellationToken ct = default);

    /// <summary>Mở file để đọc. Ném FileNotFoundException nếu không có, ArgumentException nếu path không hợp lệ.</summary>
    Task<Stream> OpenReadAsync(string path, CancellationToken ct = default);

    /// <summary>Xoá file khỏi kho (đã chắc chắn không còn tài liệu nào dùng). Không có file thì bỏ qua.</summary>
    Task DeleteAsync(string path, CancellationToken ct = default);
}
