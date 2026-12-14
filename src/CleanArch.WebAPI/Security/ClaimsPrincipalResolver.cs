using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// Principal của người gọi = <c>user:{sub}</c> + các claim <c>principal</c> trong JWT/danh tính ký (đã được xác thực)
/// + principal gán tay trong bảng <c>UserPrincipal</c>. Không đọc bất kỳ trường nào do client tự khai.
/// </summary>
public class ClaimsPrincipalResolver(IHttpContextAccessor accessor, IRepository<UserPrincipal> mappings) : IPrincipalResolver
{
    private const int MaxMappings = 500;

    public async Task<CallerIdentity> ResolveAsync(CancellationToken ct = default)
    {
        var user = accessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true || user.FindFirst("sub")?.Value is not { Length: > 0 } sub)
            return CallerIdentity.None;

        var userKey = PrincipalNormalizer.Normalize(sub);
        var mapped = await mappings.ListAsync(m => m.UserKey == userKey, m => m.PrincipalCode, m => m.Id, 0, MaxMappings, ct);

        var principals = PrincipalNormalizer.NormalizeAll(
            [$"user:{userKey}", .. user.FindAll(KvClaims.Principal).Select(c => c.Value), .. mapped]);
        return new CallerIdentity(userKey, principals.ToList(), user.HasClaim("role", KvClaims.AdminRole));
    }
}
