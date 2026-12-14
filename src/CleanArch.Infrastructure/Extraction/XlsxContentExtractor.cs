using System.Text;
using ClosedXML.Excel;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Extraction;

public class XlsxContentExtractor(ILogger<XlsxContentExtractor> logger) : IContentExtractor
{
    public bool CanHandle(string mimeType) => mimeType == FileTypes.Xlsx;

    public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default)
    {
        try
        {
            using var wb = new XLWorkbook(content);
            if (wb.Worksheets.Count > ExtractionLimits.MaxPages)
                return Task.FromResult(Result<ExtractedContent>.Failure(
                    $"Excel có quá nhiều sheet (tối đa {ExtractionLimits.MaxPages})."));

            var pages = new List<ExtractedPage>();
            var number = 0;
            foreach (var sheet in wb.Worksheets)
            {
                ct.ThrowIfCancellationRequested();
                number++;
                var sb = new StringBuilder().Append("Sheet: ").Append(sheet.Name).Append('\n');
                foreach (var row in sheet.RowsUsed().Take(ExtractionLimits.MaxRowsPerSheet))
                {
                    var cells = row.CellsUsed().Select(c => c.GetFormattedString().Trim()).Where(t => t.Length > 0);
                    var line = string.Join(" | ", cells);
                    if (line.Length > 0) sb.Append(line).Append('\n');
                }
                pages.Add(new ExtractedPage(number, sb.ToString().Trim()));
            }
            return Task.FromResult(Result<ExtractedContent>.Success(new ExtractedContent(pages)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Không đọc được Excel");
            return Task.FromResult(Result<ExtractedContent>.Failure("Không đọc được file Excel (hỏng hoặc không đúng định dạng .xlsx)."));
        }
    }
}
