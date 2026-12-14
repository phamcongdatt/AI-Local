namespace CleanArch.WebAPI.Models.Requests.Ask;

public class AskRequest
{
    public required string Question { get; set; }
    public long? ConnectorId { get; set; }
    public string? MimeType { get; set; }

    /// <summary>Phiên trò chuyện đang dùng; để trống thì server tạo phiên mới (chỉ áp dụng cho /stream).</summary>
    public long? SessionId { get; set; }
}
