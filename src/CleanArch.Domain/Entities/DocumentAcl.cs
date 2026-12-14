using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Một principal được phép xem tài liệu. Tài liệu không có dòng ACL nào thì không ai xem được (deny by default).</summary>
public class DocumentAcl : BaseEntity
{
    public long DocumentId { get; set; }
    public Document? Document { get; set; }

    /// <summary>Dạng <c>loại:giá-trị</c>, chữ thường (xem PrincipalNormalizer), ví dụ <c>group:ke-toan</c>.</summary>
    public required string Principal { get; set; }

    public AclSource Source { get; set; } = AclSource.Manual;
}
