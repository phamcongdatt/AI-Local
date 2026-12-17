namespace CleanArch.Application.Common;

public static class WellKnownPrincipals
{
    /// <summary>
    /// Mọi người đã đăng nhập của tenant. Bộ phân giải danh tính tự thêm vào, nên gán principal này cho kho/thư mục/tài liệu là
    /// "dùng chung cho cả tenant". Không bao giờ vượt sang tenant khác vì tài liệu và thư mục luôn lọc theo tenant.
    /// </summary>
    public const string Everyone = "all:tenant";
}
