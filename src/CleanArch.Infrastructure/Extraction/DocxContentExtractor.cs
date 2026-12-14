using System.Text;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Extraction;

public class DocxContentExtractor(ILogger<DocxContentExtractor> logger) : IContentExtractor
{
    public bool CanHandle(string mimeType) => mimeType == FileTypes.Docx;

    public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default)
    {
        try
        {
            using var doc = WordprocessingDocument.Open(content, isEditable: false);
            var body = doc.MainDocumentPart?.Document?.Body;
            if (body is null)
                return Task.FromResult(Result<ExtractedContent>.Failure("File Word không có nội dung."));

            var sb = new StringBuilder();
            foreach (var element in body.ChildElements)
            {
                ct.ThrowIfCancellationRequested();
                switch (element)
                {
                    case Paragraph p:
                        AppendLine(sb, p.InnerText);
                        break;
                    case Table table:
                        foreach (var row in table.Elements<TableRow>())
                            AppendLine(sb, string.Join(" | ",
                                row.Elements<TableCell>().Select(c => c.InnerText.Trim()).Where(t => t.Length > 0)));
                        break;
                }
            }

            // Word không có số trang cố định → một "trang" không đánh số.
            var pages = new[] { new ExtractedPage(null, sb.ToString().Trim()) };
            return Task.FromResult(Result<ExtractedContent>.Success(new ExtractedContent(pages)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Không đọc được Word");
            return Task.FromResult(Result<ExtractedContent>.Failure("Không đọc được file Word (hỏng hoặc không đúng định dạng .docx)."));
        }
    }

    private static void AppendLine(StringBuilder sb, string text)
    {
        var t = text.Trim();
        if (t.Length > 0) sb.Append(t).Append("\n\n");
    }
}
