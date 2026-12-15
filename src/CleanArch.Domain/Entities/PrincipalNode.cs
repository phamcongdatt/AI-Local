using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>
/// Tên hiển thị của một principal (ví dụ <c>dept:ke-toan</c> → "Phòng Kế toán") do hệ thống khách gửi kèm khi đẩy cây phân quyền.
/// Vault không tự tạo hay sửa tay: danh mục thuộc hệ thống khách.
/// </summary>
public class PrincipalNode : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    /// <summary>Principal đã chuẩn hoá, ví dụ <c>dept:ke-toan</c>.</summary>
    public required string Principal { get; set; }

    public required string DisplayName { get; set; }
}
