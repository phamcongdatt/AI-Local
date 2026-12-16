namespace CleanArch.WebAPI.Models.Requests.Search;

public class SearchByFileRequest
{
    public required IFormFile File { get; set; }

    /// <summary>Ghi chú thêm của người dùng (tuỳ chọn).</summary>
    public string? Question { get; set; }

    /// <summary>Phiên chat hiện tại để ghi lượt tìm vào; bỏ trống thì tạo phiên mới.</summary>
    public long? SessionId { get; set; }
}
