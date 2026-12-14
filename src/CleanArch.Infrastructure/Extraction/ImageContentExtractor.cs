using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.Infrastructure.Extraction;

/// <summary>Ảnh rời không có text layer: trả một trang rỗng đánh dấu cần OCR để worker chuyển sang bước OCR.</summary>
public class ImageContentExtractor : IContentExtractor
{
    public bool CanHandle(string mimeType) => FileTypes.IsImage(mimeType);

    public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default) =>
        Task.FromResult(Result<ExtractedContent>.Success(
            new ExtractedContent([new ExtractedPage(1, string.Empty, NeedsOcr: true)])));
}
