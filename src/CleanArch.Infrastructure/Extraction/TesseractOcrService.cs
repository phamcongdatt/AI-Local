using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tesseract;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Rendering.Skia;

namespace CleanArch.Infrastructure.Extraction;

/// <summary>OCR bằng Tesseract (dữ liệu "vie"). PDF được render từng trang thành PNG bằng PdfPig.Rendering.Skia.</summary>
public sealed class TesseractOcrService(IOptions<OcrOptions> options, ILogger<TesseractOcrService> logger)
    : IOcrService, IDisposable
{
    // TesseractEngine không an toàn đa luồng → dùng một engine và tuần tự hoá các lần gọi.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TesseractEngine? _engine;

    public async Task<Result<IReadOnlyList<ExtractedPage>>> RecognizeAsync(
        Stream content, string mimeType, IReadOnlyCollection<int> pageNumbers, CancellationToken ct = default)
    {
        var o = options.Value;
        if (!o.Enabled)
            return Result<IReadOnlyList<ExtractedPage>>.Failure("OCR đang tắt.");

        var tessdata = Path.GetFullPath(o.TessdataPath);
        if (!File.Exists(Path.Combine(tessdata, $"{o.Language}.traineddata")))
            return Result<IReadOnlyList<ExtractedPage>>.Failure(
                $"Thiếu dữ liệu OCR {o.Language}.traineddata trong {tessdata}.");

        await _gate.WaitAsync(ct);
        try
        {
            _engine ??= new TesseractEngine(tessdata, o.Language, EngineMode.LstmOnly);
            var pages = new List<ExtractedPage>(pageNumbers.Count);

            if (FileTypes.IsImage(mimeType))
            {
                using var ms = new MemoryStream();
                await content.CopyToAsync(ms, ct);
                pages.Add(Recognize(ms.ToArray(), pageNumber: 1));
            }
            else
            {
                using var pdf = PdfDocument.Open(content);
                pdf.AddSkiaPageFactory();
                foreach (var number in pageNumbers.Order())
                {
                    ct.ThrowIfCancellationRequested();
                    using var png = pdf.GetPageAsPng(number, (float)o.RenderScale);
                    pages.Add(Recognize(png.ToArray(), number));
                }
            }
            return Result<IReadOnlyList<ExtractedPage>>.Success(pages);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "OCR thất bại");
            return Result<IReadOnlyList<ExtractedPage>>.Failure("OCR thất bại (file hỏng hoặc không đọc được ảnh).");
        }
        finally
        {
            _gate.Release();
        }
    }

    private ExtractedPage Recognize(byte[] image, int pageNumber)
    {
        using var pix = Pix.LoadFromMemory(image);
        using var page = _engine!.Process(pix);
        var text = page.GetText().Trim();
        var confidence = page.GetMeanConfidence(); // 0..1
        if (confidence < IngestPolicy.LowOcrConfidence)
            logger.LogWarning("Trang {Page} OCR kém (độ tin cậy {Confidence:P0})", pageNumber, confidence);
        return new ExtractedPage(pageNumber, text, NeedsOcr: false, OcrConfidence: confidence);
    }

    public void Dispose()
    {
        _engine?.Dispose();
        _gate.Dispose();
    }
}
