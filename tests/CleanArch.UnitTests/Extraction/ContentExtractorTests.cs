using System.Text;
using ClosedXML.Excel;
using CleanArch.Application.Common;
using CleanArch.Infrastructure.Extraction;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Extraction;

public class ContentExtractorTests
{
    private static FileStream Fixture(string name) =>
        File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public async Task Pdf_ExtractsTextPerPage_WithPageNumbers()
    {
        await using var s = Fixture("HopDong_ABC.pdf");
        var r = await new PdfContentExtractor(NullLogger<PdfContentExtractor>.Instance).ExtractAsync(s);

        Assert.True(r.IsSuccess);
        Assert.Equal([1, 2], r.Value!.Pages.Select(p => p.PageNumber!.Value));
        Assert.Contains("3.450.000.000", r.Value.Pages[0].Text);
        Assert.Contains("24 tháng", r.Value.Pages[1].Text);
        Assert.All(r.Value.Pages, p => Assert.False(p.NeedsOcr));
    }

    [Fact]
    public async Task Pdf_ScannedPage_IsFlaggedNeedsOcr()
    {
        await using var s = Fixture("Scan_BienBan_BanGiao.pdf");
        var r = await new PdfContentExtractor(NullLogger<PdfContentExtractor>.Instance).ExtractAsync(s);

        Assert.True(r.IsSuccess);
        Assert.All(r.Value!.Pages, p => Assert.True(p.NeedsOcr));
    }

    [Fact]
    public async Task Pdf_CorruptFile_ReturnsFailureInsteadOfThrowing()
    {
        using var s = new MemoryStream("không phải pdf"u8.ToArray());
        var r = await new PdfContentExtractor(NullLogger<PdfContentExtractor>.Instance).ExtractAsync(s);

        Assert.False(r.IsSuccess);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public async Task Docx_ExtractsParagraphText_WithoutPageNumber()
    {
        await using var s = Fixture("QuyChe_NhanSu.docx");
        var r = await new DocxContentExtractor(NullLogger<DocxContentExtractor>.Instance).ExtractAsync(s);

        Assert.True(r.IsSuccess);
        var page = Assert.Single(r.Value!.Pages);
        Assert.Null(page.PageNumber);
        Assert.Contains("12 ngày phép năm", page.Text);
        Assert.Contains("85%", page.Text);
    }

    [Fact]
    public async Task Docx_CorruptFile_ReturnsFailure()
    {
        using var s = new MemoryStream("x"u8.ToArray());
        var r = await new DocxContentExtractor(NullLogger<DocxContentExtractor>.Instance).ExtractAsync(s);
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public async Task Xlsx_EachSheetIsAPage_RowsJoinedByPipe()
    {
        using var ms = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var a = wb.AddWorksheet("Lương");
            a.Cell(1, 1).Value = "Tên"; a.Cell(1, 2).Value = "Lương";
            a.Cell(2, 1).Value = "An"; a.Cell(2, 2).Value = 18500000;
            wb.AddWorksheet("Phụ cấp").Cell(1, 1).Value = "Ăn trưa";
            wb.SaveAs(ms);
        }
        ms.Position = 0;

        var r = await new XlsxContentExtractor(NullLogger<XlsxContentExtractor>.Instance).ExtractAsync(ms);

        Assert.True(r.IsSuccess);
        Assert.Equal(2, r.Value!.Pages.Count);
        Assert.Contains("Sheet: Lương", r.Value.Pages[0].Text);
        Assert.Contains("An | 18500000", r.Value.Pages[0].Text);
        Assert.Equal(2, r.Value.Pages[1].PageNumber);
    }

    [Fact]
    public async Task Text_Utf8WithBom_IsDecodedWithoutBom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Nghỉ Tết 7 ngày")).ToArray();
        var r = await new TextContentExtractor().ExtractAsync(new MemoryStream(bytes));

        Assert.Equal("Nghỉ Tết 7 ngày", r.Value!.Pages[0].Text);
    }

    [Fact]
    public async Task Text_Windows1258_FallsBackFromInvalidUtf8_AndNormalizesToNfc()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // cp1258 chỉ có ê + dấu nặng tổ hợp (U+0323), không có "ệ" dựng sẵn.
        var bytes = Encoding.GetEncoding(1258).GetBytes("Vi\u00EA\u0323t Nam");
        var r = await new TextContentExtractor().ExtractAsync(new MemoryStream(bytes));

        Assert.Equal("Việt Nam", r.Value!.Pages[0].Text);
    }

    [Theory]
    [InlineData("a.PDF", FileTypes.Pdf)]
    [InlineData("a.docx", FileTypes.Docx)]
    [InlineData("a.xlsx", FileTypes.Xlsx)]
    [InlineData("a.txt", FileTypes.Text)]
    public void FileTypes_MapsExtensionCaseInsensitive(string name, string mime) =>
        Assert.Equal(mime, FileTypes.GetMimeType(name));

    [Theory]
    [InlineData("a.exe")]
    [InlineData("a.doc")]
    [InlineData("noext")]
    public void FileTypes_UnsupportedReturnsNull(string name) => Assert.Null(FileTypes.GetMimeType(name));
}
