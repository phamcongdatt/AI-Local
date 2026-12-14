using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class OcrOptions
{
    public const string SectionName = "Ocr";

    /// <summary>Tắt thì bản scan không được OCR (tài liệu scan sẽ báo cần OCR).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Thư mục chứa vie.traineddata (dữ liệu ngôn ngữ Tesseract).</summary>
    [Required]
    public string TessdataPath { get; set; } = "tessdata";

    [Required]
    public string Language { get; set; } = "vie";

    /// <summary>Hệ số phóng khi render trang PDF thành ảnh (72 DPI × hệ số); ~300 DPI cho kết quả tốt.</summary>
    [Range(1.0, 6.0)]
    public double RenderScale { get; set; } = 4.0;
}
