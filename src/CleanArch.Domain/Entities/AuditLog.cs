using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Nhật ký truy cập (FR-ACL-009). Chỉ lưu id chunk/tài liệu, không lưu nội dung chunk (BR-ACL-08).</summary>
public class AuditLog : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    public DateTime At { get; set; }
    public required string UserKey { get; set; }

    /// <summary>Loại hành động, xem AuditActions (search, ask, file.open, file.denied, acl.sync).</summary>
    public required string Action { get; set; }

    public string? Query { get; set; }

    /// <summary>Id chunk người dùng được thấy, cách nhau bằng dấu phẩy.</summary>
    public string ChunkIds { get; set; } = "";

    /// <summary>Id tài liệu người dùng được thấy, cách nhau bằng dấu phẩy.</summary>
    public string DocumentIds { get; set; } = "";
}
