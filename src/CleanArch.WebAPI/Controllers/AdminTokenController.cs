using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Controllers;

/// <summary>
/// Cổng đổi chữ ký HMAC của hệ thống ngoài lấy JWT ngắn hạn để vào giao diện Vault với tư cách quản trị (hoặc người duyệt xoá)
/// của chính tenant mình. Tenant do keyId đã xác thực quyết định, không do client khai. Mặc định tắt: keyId phải được liệt kê ở
/// <see cref="SignedIdentityOptions.AdminExchangeKeys"/>, và chữ ký phải cố ý ký kèm principal <see cref="AdminPrincipal"/> hoặc
/// <see cref="TrashPolicy.ApproverPrincipal"/> (nên một request tìm kiếm bình thường bị phát lại cũng không đổi được token quản trị).
/// </summary>
[ApiController]
[Route("api/auth/admin-token")]
[Authorize(AuthenticationSchemes = AuthSchemes.Signed)]
public class AdminTokenController(JwtTokenIssuer issuer, IPrincipalResolver principals, ITenantContext tenant,
    AuditRecorder audit, IOptions<AuthOptions> options) : ControllerBase
{
    /// <summary>Principal (có trong chữ ký) báo hệ thống khách muốn người này là quản trị tenant.</summary>
    public const string AdminPrincipal = "role:vault-admin";

    private const string Denied = "Khoá này không được đổi lấy token quản trị.";

    [HttpPost]
    public async Task<IActionResult> Exchange(CancellationToken ct)
    {
        var signed = options.Value.SignedIdentity;
        var keyId = Request.Headers[SignedIdentityAuthenticationHandler.KeyIdHeader].ToString();
        if (!signed.AdminExchangeKeys.Contains(keyId, StringComparer.Ordinal)) return StatusCode(StatusCodes.Status403Forbidden, new { error = Denied });

        // Tenant bị khoá hoặc không tồn tại → resolver trả danh tính rỗng.
        var caller = await principals.ResolveAsync(ct);
        if (caller.UserKey == CallerIdentity.Anonymous) return Unauthorized(new { error = "Danh tính không hợp lệ." });

        var declared = User.FindAll(KvClaims.Principal).Select(c => c.Value).ToList();
        var isAdmin = declared.Contains(AdminPrincipal);
        if (!isAdmin && !declared.Contains(TrashPolicy.ApproverPrincipal))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = Denied });

        var tokenPrincipals = declared.Where(p => p != AdminPrincipal).ToList(); // marker chỉ để báo ý định, không đưa vào token
        var lifetime = TimeSpan.FromMinutes(Math.Clamp(signed.AdminTokenMinutes, 1, 240));
        var (token, expiresAt) = issuer.Issue(caller.UserKey, tokenPrincipals, isAdmin, tenant.TenantId, lifetime: lifetime);
        await audit.RecordAsync(caller.UserKey, AuditActions.AuthAdminToken, isAdmin ? "quản trị tenant" : "người duyệt xoá", [], [], ct);
        return Ok(new { token, expiresAt, userKey = caller.UserKey, principals = tokenPrincipals, isAdmin, isSuperAdmin = false, tenantId = tenant.TenantId });
    }
}
