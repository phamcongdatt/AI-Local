using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <param name="PageNumber">Số trang bắt đầu từ 1; null nếu định dạng không có khái niệm trang (Word, txt).</param>
/// <param name="NeedsOcr">true nếu trang gần như không có text layer (bản scan) và cần OCR.</param>
/// <param name="OcrConfidence">Độ tin cậy OCR 0..1; null nếu text lấy từ text layer.</param>
public record ExtractedPage(int? PageNumber, string Text, bool NeedsOcr = false, double? OcrConfidence = null);

public record ExtractedContent(IReadOnlyList<ExtractedPage> Pages);

/// <summary>Trích text từ một loại file. Mỗi loại một cài đặt, chọn theo MIME.</summary>
public interface IContentExtractor
{
    bool CanHandle(string mimeType);

    /// <summary>Stream phải đọc và tua được (seekable). Lỗi file hỏng trả Failure, không ném exception.</summary>
    Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default);
}
