using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CleanArch.Infrastructure.Extraction;

public class PdfContentExtractor(ILogger<PdfContentExtractor> logger) : IContentExtractor
{
    public bool CanHandle(string mimeType) => mimeType == FileTypes.Pdf;

    // Thư viện PdfPig đồng bộ; extractor chạy trong worker nền nên không cần bọc Task.Run.
    public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            if (pdf.NumberOfPages > ExtractionLimits.MaxPages)
                return Task.FromResult(Result<ExtractedContent>.Failure(
                    $"PDF có quá nhiều trang (tối đa {ExtractionLimits.MaxPages})."));

            var pages = new List<ExtractedPage>(pdf.NumberOfPages);
            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                var text = ContentOrderTextExtractor.GetText(page).Trim();
                var needsOcr = text.Count(c => !char.IsWhiteSpace(c)) < ExtractionLimits.MinTextCharsPerPage;
                pages.Add(new ExtractedPage(page.Number, text, needsOcr));
            }
            return Task.FromResult(Result<ExtractedContent>.Success(new ExtractedContent(pages)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Không đọc được PDF");
            return Task.FromResult(Result<ExtractedContent>.Failure("Không đọc được file PDF (hỏng hoặc có mật khẩu)."));
        }
    }
}
