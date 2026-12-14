using System.Text;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.Infrastructure.Extraction;

public class TextContentExtractor : IContentExtractor
{
    /// <summary>Windows-1258: bảng mã tiếng Việt cũ, dùng khi file không phải UTF-8.</summary>
    private const int VietnameseCodePage = 1258;

    static TextContentExtractor() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public bool CanHandle(string mimeType) => mimeType == FileTypes.Text;

    public async Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        string text;
        try
        {
            // UTF-8 chặt (ném lỗi nếu byte không hợp lệ); BOM được tự bỏ qua.
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.GetEncoding(VietnameseCodePage).GetString(bytes);
        }

        // Windows-1258 dùng dấu tổ hợp → chuẩn hoá về NFC để tìm kiếm và so khớp tiếng Việt nhất quán.
        text = text.TrimStart('\uFEFF').Normalize(NormalizationForm.FormC).Trim();
        return Result<ExtractedContent>.Success(new ExtractedContent([new ExtractedPage(null, text)]));
    }
}
