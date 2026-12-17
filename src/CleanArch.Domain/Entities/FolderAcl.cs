using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Một principal được xem mọi tài liệu trong thư mục này và các thư mục con.</summary>
public class FolderAcl : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    public long FolderId { get; set; }
    public Folder? Folder { get; set; }

    /// <summary>Dạng <c>loại:giá-trị</c>, chữ thường (xem PrincipalNormalizer).</summary>
    public required string Principal { get; set; }
}
