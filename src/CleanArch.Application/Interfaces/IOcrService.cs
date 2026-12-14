using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <summary>OCR cho trang scan (PDF không có text layer) hoặc ảnh rời.</summary>
public interface IOcrService
{
    /// <summary>
    /// Nhận dạng chữ ở các trang chỉ định. Số trang bắt đầu từ 1 (ảnh rời chỉ có trang 1).
    /// Trả về ExtractedPage có OcrConfidence. Failure nếu OCR tắt, thiếu dữ liệu ngôn ngữ hoặc file không đọc được.
    /// </summary>
    Task<Result<IReadOnlyList<ExtractedPage>>> RecognizeAsync(
        Stream content, string mimeType, IReadOnlyCollection<int> pageNumbers, CancellationToken ct = default);
}
