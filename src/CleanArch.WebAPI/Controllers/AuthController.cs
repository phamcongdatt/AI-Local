using CleanArch.Application.Common;
using CleanArch.WebAPI.Filters;
using CleanArch.WebAPI.Models.Requests.Auth;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Chỉ để phát triển/kiểm thử: cấp JWT cho người dùng tuỳ ý. Ngoài Development trả 404. Sản phẩm thật dùng SSO/OIDC.</remarks>
[ApiController]
[Route("api/auth")]
[DevelopmentOnly]
[AllowAnonymous]
public class AuthController(JwtTokenIssuer issuer) : ControllerBase
{
    [HttpPost("dev-token")]
    public IActionResult DevToken([FromBody] DevTokenRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.UserKey) || req.UserKey.Any(c => char.IsWhiteSpace(c) || c == ':'))
            return BadRequest(new { error = "UserKey không hợp lệ." });
        if (req.Principals.Any(p => !PrincipalNormalizer.IsValid(p)))
            return BadRequest(new { error = "Principal phải có dạng loại:giá-trị (ví dụ user, group, role, department)." });

        var (token, expiresAt) = issuer.Issue(PrincipalNormalizer.Normalize(req.UserKey),
            PrincipalNormalizer.NormalizeAll(req.Principals), req.IsAdmin,
            req.TenantId ?? CleanArch.Domain.Entities.Tenant.DefaultId, req.IsSuperAdmin);
        return Ok(new { token, expiresAt });
    }
}
