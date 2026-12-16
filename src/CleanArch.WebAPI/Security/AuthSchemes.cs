namespace CleanArch.WebAPI.Security;

public static class AuthSchemes
{
    public const string Bearer = "Bearer";
    public const string Signed = "SignedIdentity";

    /// <summary>Chấp nhận JWT hoặc danh tính ký HMAC của hệ thống ngoài.</summary>
    public const string Any = Bearer + "," + Signed;
}

public static class AuthPolicies
{
    /// <summary>Quản trị kho: chỉ JWT có role admin.</summary>
    public const string Admin = "Admin";

    /// <summary>Quản trị nền tảng: quản lý tenant. Khác Admin (chỉ quản trị kho trong phạm vi tenant của mình).</summary>
    public const string SuperAdmin = "SuperAdmin";
}

public static class KvClaims
{
    public const string Principal = "principal";
    public const string AdminRole = "admin";
    public const string SuperAdminRole = "superadmin";

    /// <summary>Id tenant của người gọi; chỉ do JWT/danh tính ký đã xác thực mang theo.</summary>
    public const string Tenant = "tenant";

    /// <summary>Phạm vi của token: token widget nhúng mang <see cref="EmbedScope"/> và chỉ được gọi vài API hỏi đáp.</summary>
    public const string Scope = "scope";
    public const string EmbedScope = "embed";
}
