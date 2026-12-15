using System.Security.Claims;
using System.Text.Encodings.Web;
using CleanArch.Application.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// Xác thực hệ thống ngoài gọi hộ người dùng: <c>X-Api-Key</c>, <c>X-Timestamp</c>, <c>X-Identity-User</c>,
/// <c>X-Identity-Principals</c> (cách nhau dấu phẩy), <c>X-Signature</c> (HMAC-SHA256). Chữ ký sai trả 401 (T12).
/// </summary>
public class SignedIdentityAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SignedIdentityVerifier verifier,
    IOptions<AuthOptions> authOptions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string KeyIdHeader = "X-Api-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Không có header này nghĩa là không dùng cơ chế ký: để scheme khác (JWT) xử lý.
        if (!Request.Headers.ContainsKey(KeyIdHeader)) return Task.FromResult(AuthenticateResult.NoResult());

        var h = Request.Headers;
        var verified = verifier.Verify(h[KeyIdHeader], h["X-Timestamp"], h["X-Identity-User"],
            h["X-Identity-Principals"], h["X-Signature"]);
        if (!verified.IsSuccess) return Task.FromResult(AuthenticateResult.Fail(verified.Error!));

        var claims = new List<Claim> { new("sub", verified.Value!.UserKey) };
        var keyTenants = authOptions.Value.SignedIdentity.KeyTenants;
        var tenantId = keyTenants.TryGetValue(h[KeyIdHeader].ToString(), out var mapped) && mapped > 0 ? mapped : Domain.Entities.Tenant.DefaultId;
        claims.Add(new(KvClaims.Tenant, tenantId.ToString()));
        claims.AddRange(verified.Value.Principals.Select(p => new Claim(KvClaims.Principal, p)));
        var identity = new ClaimsIdentity(claims, Scheme.Name, "sub", "role");
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
