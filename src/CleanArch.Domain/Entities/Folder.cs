using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>
/// Thư mục lồng nhau. Thư mục gốc (<see cref="ParentId"/> = null) chính là một "kho". Quyền xem đặt ở <see cref="Acls"/> và được
/// ghi sẵn xuống ACL của các tài liệu bên dưới (nguồn <see cref="AclSource.Folder"/>).
/// </summary>
public class Folder : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    public long? ParentId { get; set; }
    public Folder? Parent { get; set; }

    public required string Name { get; set; }

    /// <summary>Chỉ có ý nghĩa với kho (thư mục gốc).</summary>
    public FolderKind Kind { get; set; } = FolderKind.Other;

    public List<FolderAcl> Acls { get; set; } = [];
}
