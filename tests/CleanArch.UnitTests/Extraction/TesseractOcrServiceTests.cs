using CleanArch.Application.Common;
using CleanArch.Infrastructure.Extraction;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CleanArch.UnitTests.Extraction;

/// <summary>
/// Chạy Tesseract thật trên bản scan mẫu. Cần vie.traineddata ở D:\AI-Local\tessdata (không commit);
/// thiếu thì bỏ qua để CI/máy khác không bị đỏ.
/// </summary>
public class TesseractOcrServiceTests
{
    private static string? FindTessdata()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tessdata");
            if (File.Exists(Path.Combine(candidate, "vie.traineddata"))) return candidate;
        }
        return null;
    }

    private static TesseractOcrService Create(string tessdata, bool enabled = true) =>
        new(MsOptions.Create(new OcrOptions { TessdataPath = tessdata, Enabled = enabled }),
            NullLogger<TesseractOcrService>.Instance);

    [Fact]
    public async Task ScannedPdf_IsRecognized_WithVietnameseTextAndConfidence()
    {
        var tessdata = FindTessdata();
        if (tessdata is null) return; // chưa có dữ liệu OCR trên máy này

        using var ocr = Create(tessdata);
        await using var pdf = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Scan_BienBan_BanGiao.pdf"));
        var r = await ocr.RecognizeAsync(pdf, FileTypes.Pdf, [1]);

        Assert.True(r.IsSuccess, r.Error);
        var page = Assert.Single(r.Value!);
        Assert.Equal(1, page.PageNumber);
        Assert.InRange(page.OcrConfidence!.Value, 0.5, 1.0);
        Assert.Contains("20/10/2026", page.Text);
        Assert.Contains("máy in", page.Text);
    }

    [Fact]
    public async Task Disabled_ReturnsFailure()
    {
        using var ocr = Create("khong-ton-tai", enabled: false);
        var r = await ocr.RecognizeAsync(new MemoryStream([1]), FileTypes.Pdf, [1]);
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public async Task MissingLanguageData_ReturnsFailureNotException()
    {
        using var ocr = Create(Path.Combine(Path.GetTempPath(), "kv-no-tessdata"));
        var r = await ocr.RecognizeAsync(new MemoryStream([1]), FileTypes.Pdf, [1]);
        Assert.False(r.IsSuccess);
        Assert.Contains("traineddata", r.Error);
    }
}
