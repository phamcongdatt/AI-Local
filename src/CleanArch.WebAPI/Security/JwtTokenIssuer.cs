using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CleanArch.WebAPI.Security;

/// <remarks>Chỉ phục vụ phát triển/kiểm thử (AuthController bị khoá ngoài Development). Sản phẩm thật dùng SSO/OIDC.</remarks>
public class JwtTokenIssuer(IOptions<AuthOptions> options, TimeProvider clock)
{
    public (string Token, DateTime ExpiresAt) Issue(string userKey, IEnumerable<string> principals, bool isAdmin,
        long tenantId = Domain.Entities.Tenant.DefaultId, bool isSuperAdmin = false,
        TimeSpan? lifetime = null, string? scope = null)
    {
        var jwt = options.Value.Jwt;
        var expires = clock.GetUtcNow().UtcDateTime.Add(lifetime ?? TimeSpan.FromMinutes(jwt.ExpiryMinutes));

        var claims = new List<Claim> { new("sub", userKey) };
        claims.AddRange(principals.Select(p => new Claim(KvClaims.Principal, p)));
        claims.Add(new Claim(KvClaims.Tenant, tenantId.ToString()));
        if (scope is not null) claims.Add(new Claim(KvClaims.Scope, scope));
        if (isAdmin) claims.Add(new Claim("role", KvClaims.AdminRole));
        if (isSuperAdmin) claims.Add(new Claim("role", KvClaims.SuperAdminRole));

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)), SecurityAlgorithms.HmacSha256)
        });
        return (token, expires);
    }
}
