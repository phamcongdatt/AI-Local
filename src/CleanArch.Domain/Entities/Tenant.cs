using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>
/// Một hệ thống khách dùng chung kho. Tài liệu, connector, ánh xạ principal, phiên chat và nhật ký truy cập đều thuộc
/// đúng một tenant; principal trùng tên ở hai tenant là hai thứ khác nhau và không bao giờ nhìn thấy dữ liệu của nhau.
/// </summary>
public class Tenant : BaseEntity
{
    /// <summary>Id của tenant mặc định, được seed trong migration; dữ liệu có từ trước khi có tenant thuộc về đây.</summary>
    public const long DefaultId = 1;

    /// <summary>Mã ngắn, duy nhất, chữ thường (ví dụ <c>erp-a</c>).</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
}
