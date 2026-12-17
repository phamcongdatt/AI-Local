namespace CleanArch.WebAPI.Models.Requests.Documents;

public class UploadDocumentRequest
{
    public required IFormFile File { get; set; }
    public string? Title { get; set; }

    /// <summary>Mã tài liệu ở hệ thống gốc; gửi lại cùng mã với nội dung khác sẽ tạo phiên bản mới.</summary>
    public string? ExternalId { get; set; }

    /// <summary>Principal được xem tài liệu (<c>group:ke-toan</c>, lặp field <c>acl</c>); bỏ trống thì không ai xem được.</summary>
    public List<string>? Acl { get; set; }

    /// <summary>Kho và thư mục chứa tài liệu, dạng <c>Kho/Thư mục/Thư mục con</c>; thiếu thì tự tạo. Bỏ trống thì giữ nguyên vị trí.</summary>
    public string? Path { get; set; }
}
