using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

public class Document : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    public long ConnectorId { get; set; }
    public Connector? Connector { get; set; }

    /// <summary>Mã bản ghi ở hệ thống gốc; unique cùng ConnectorId.</summary>
    public string? ExternalId { get; set; }

    public required string Title { get; set; }

    /// <summary>SHA-256 (hex, 64 ký tự) của nội dung file, dùng chống trùng.</summary>
    public required string ContentHash { get; set; }

    /// <summary>Đường dẫn trong IFileStore.</summary>
    public required string FilePath { get; set; }

    public required string MimeType { get; set; }
    public long FileSize { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Pending;

    /// <summary>Số phiên bản, bắt đầu từ 1. Cùng (ConnectorId, ExternalId) mà nội dung đổi thì tăng lên.</summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Chỉ phiên bản đang hiệu lực (true) mới được tìm kiếm. Chunk của bản cũ được giữ lại nhưng coi như vô hiệu
    /// vì thuộc tài liệu có IsCurrent = false; mọi truy vấn chunk phải lọc theo cờ này.
    /// </summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Phiên bản liền trước (nếu có).</summary>
    public long? PreviousVersionId { get; set; }

    public List<DocumentChunk> Chunks { get; set; } = [];
    public List<DocumentAcl> Acls { get; set; } = [];
}
