using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Bảng ánh xạ cấu hình tay: người dùng (UserKey) thuộc những principal nào (FR-ACL-005a).</summary>
public class UserPrincipal : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    /// <summary>Định danh người dùng, chữ thường (ví dụ <c>nam</c>).</summary>
    public required string UserKey { get; set; }

    /// <summary>Principal đã chuẩn hoá, ví dụ <c>group:ke-toan</c>.</summary>
    public required string PrincipalCode { get; set; }
}
