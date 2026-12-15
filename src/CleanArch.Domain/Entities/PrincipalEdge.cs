using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>
/// Cạnh cây phân quyền của một tenant: thành viên của <see cref="ChildPrincipal"/> đương nhiên cũng thuộc
/// <see cref="ParentPrincipal"/> (ví dụ <c>group:ke-toan-hn</c> → <c>group:ke-toan</c>). Cho phép tái hiện cây phòng ban/vai trò
/// của hệ thống khách mà không phải liệt kê hết principal cho từng người.
/// </summary>
public class PrincipalEdge : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    /// <summary>Principal con đã chuẩn hoá, ví dụ <c>group:ke-toan-hn</c>.</summary>
    public required string ChildPrincipal { get; set; }

    /// <summary>Principal cha đã chuẩn hoá, ví dụ <c>group:ke-toan</c>.</summary>
    public required string ParentPrincipal { get; set; }
}
