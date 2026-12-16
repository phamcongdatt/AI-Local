namespace CleanArch.WebAPI.Models.Requests.Search;

public class SearchByFileRequest
{
    public required IFormFile File { get; set; }

    /// <summary>Ghi chú thêm của người dùng (tuỳ chọn).</summary>
    public string? Question { get; set; }
}
