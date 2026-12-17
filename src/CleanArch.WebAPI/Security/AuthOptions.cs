using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Security;

public class AuthOptions
{
    public const string SectionName = "Auth";

    [ValidateObjectMembers] public JwtOptions Jwt { get; set; } = new();
    public SignedIdentityOptions SignedIdentity { get; set; } = new();
    [ValidateObjectMembers] public EmbedOptions Embed { get; set; } = new();
}

public class EmbedOptions
{
    /// <summary>Thời gian sống của token widget nhúng; ngắn vì token nằm ở trình duyệt của người dùng.</summary>
    [Range(1, 60)] public int TokenMinutes { get; set; } = 10;
}

public class JwtOptions
{
    /// <summary>Khoá ký HS256, lấy từ biến môi trường <c>Auth__Jwt__Key</c>, tối thiểu 32 ký tự.</summary>
    [Required, MinLength(32)] public string Key { get; set; } = "";
    [Required] public string Issuer { get; set; } = "KnowledgeVault";
    [Required] public string Audience { get; set; } = "KnowledgeVault";
    [Range(1, 1440)] public int ExpiryMinutes { get; set; } = 60;
}

public class SignedIdentityOptions
{
    public const int MinSecretLength = 16;

    /// <summary>keyId → secret của từng hệ thống ngoài (<c>Auth__SignedIdentity__Secrets__{keyId}</c>).</summary>
    public Dictionary<string, string> Secrets { get; set; } = [];

    /// <summary>
    /// keyId → id tenant (<c>Auth__SignedIdentity__KeyTenants__{keyId}</c>). keyId không khai báo ở đây thuộc tenant mặc định.
    /// Tenant được quyết định bởi keyId đã xác thực chữ ký, không phải do client gửi lên.
    /// </summary>
    public Dictionary<string, long> KeyTenants { get; set; } = [];

    [Range(1, 3600)] public int MaxSkewSeconds { get; set; } = 300;

    /// <summary>
    /// Các keyId được đổi chữ ký HMAC lấy JWT quản trị tenant (<c>POST /api/auth/admin-token</c>,
    /// <c>Auth__SignedIdentity__AdminExchangeKeys__0</c>...). Rỗng = tắt cho mọi khoá.
    /// </summary>
    public List<string> AdminExchangeKeys { get; set; } = [];

    /// <summary>
    /// Các keyId được gọi API quản lý tenant bằng chữ ký HMAC (<c>/api/external/*</c>: tài liệu, thùng rác, cây phân quyền, nhật ký truy cập,
    /// <c>Auth__SignedIdentity__TenantApiKeys__0</c>...). Rỗng = tắt cho mọi khoá. Độc lập với <see cref="AdminExchangeKeys"/>.
    /// </summary>
    public List<string> TenantApiKeys { get; set; } = [];

    /// <summary>Thời gian sống của JWT quản trị đổi từ chữ ký; kẹp trong 1–240 phút.</summary>
    public int AdminTokenMinutes { get; set; } = 30;
}

public class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options) =>
        options.SignedIdentity.Secrets.Any(s => s.Value.Length < SignedIdentityOptions.MinSecretLength)
            ? ValidateOptionsResult.Fail($"Mỗi secret danh tính ký phải dài ít nhất {SignedIdentityOptions.MinSecretLength} ký tự.")
            : ValidateOptionsResult.Success;
}
