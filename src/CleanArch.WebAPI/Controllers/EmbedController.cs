using CleanArch.Application.Interfaces;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Controllers;

/// <summary>
/// Cấp token ngắn hạn cho widget nhúng. Máy chủ của hệ thống khách ký danh tính (HMAC) rồi gọi đây; trình duyệt chỉ nhận
/// token hết hạn nhanh và bị giới hạn phạm vi hỏi đáp, nên secret ký không bao giờ ra khỏi máy chủ khách.
/// </summary>
[ApiController]
[Route("api/embed")]
[Authorize(AuthenticationSchemes = AuthSchemes.Signed)]
public class EmbedController(JwtTokenIssuer issuer, IPrincipalResolver principals, ITenantContext tenant, IOptions<AuthOptions> options) : ControllerBase
{
    [HttpPost("token")]
    public async Task<IActionResult> Token(CancellationToken ct)
    {
        // Tenant bị khoá hoặc không tồn tại → resolver trả danh tính rỗng: không cấp token.
        var caller = await principals.ResolveAsync(ct);
        if (caller.UserKey == CallerIdentity.Anonymous) return Unauthorized(new { error = "Danh tính không hợp lệ." });

        // Chỉ chuyển các principal đã được chữ ký xác nhận; phần mở rộng theo cây phân quyền do server tính lại ở mỗi lần hỏi.
        var declared = User.FindAll(KvClaims.Principal).Select(c => c.Value);
        var (token, expiresAt) = issuer.Issue(caller.UserKey, declared, isAdmin: false, tenant.TenantId,
            lifetime: TimeSpan.FromMinutes(options.Value.Embed.TokenMinutes), scope: KvClaims.EmbedScope);
        return Ok(new { token, expiresAt });
    }
}
