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
}

public static class KvClaims
{
    public const string Principal = "principal";
    public const string AdminRole = "admin";
}
