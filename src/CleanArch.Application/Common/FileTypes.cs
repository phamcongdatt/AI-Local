namespace CleanArch.Application.Common;

/// <summary>Các loại file được nạp. Loại file suy ra từ phần mở rộng ở server, không tin MIME do client gửi.</summary>
public static class FileTypes
{
    public const string Pdf = "application/pdf";
    public const string Docx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string Text = "text/plain";
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";

    private static readonly Dictionary<string, string> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = Pdf,
        [".docx"] = Docx,
        [".xlsx"] = Xlsx,
        [".txt"] = Text,
        [".png"] = Png,
        [".jpg"] = Jpeg,
        [".jpeg"] = Jpeg,
    };

    /// <summary>Ảnh rời: không có text layer, luôn phải OCR.</summary>
    public static bool IsImage(string mimeType) => mimeType is Png or Jpeg;

    public static IReadOnlyCollection<string> SupportedExtensions => ByExtension.Keys;

    /// <summary>Phần mở rộng chuẩn (kèm dấu chấm) của MIME; rỗng nếu không biết.</summary>
    public static string GetExtension(string mimeType) => mimeType switch
    {
        Pdf => ".pdf", Docx => ".docx", Xlsx => ".xlsx", Text => ".txt", Png => ".png", Jpeg => ".jpg", _ => ""
    };

    /// <summary>MIME theo phần mở rộng của tên file; null nếu không hỗ trợ.</summary>
    public static string? GetMimeType(string fileName) =>
        ByExtension.TryGetValue(Path.GetExtension(fileName), out var mime) ? mime : null;
}
