using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>
/// Một origin (ví dụ <c>https://erp.congty.vn</c>) được phép nhúng widget Knowledge Vault vào trang của nó.
/// Chủ ý KHÔNG thuộc <see cref="ITenantScoped"/>: bảng này do superadmin quản lý, và trang <c>/embed</c> tra cứu khi chưa xác thực.
/// </summary>
public class TenantEmbedOrigin : BaseEntity
{
    public long TenantId { get; set; }

    /// <summary>Origin đã chuẩn hoá: scheme + host (+ port), chữ thường, không có đường dẫn.</summary>
    public required string Origin { get; set; }
}
