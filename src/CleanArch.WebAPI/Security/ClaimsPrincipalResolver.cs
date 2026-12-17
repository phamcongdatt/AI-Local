using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// Principal của người gọi = <c>user:{sub}</c> + các claim <c>principal</c> trong JWT/danh tính ký (đã được xác thực)
/// + <see cref="WellKnownPrincipals.Everyone"/> (mọi người đã đăng nhập của tenant) + principal gán tay trong bảng <c>UserPrincipal</c>, rồi mở rộng lên các principal cha theo <c>PrincipalEdge</c>. Không đọc bất kỳ trường nào do client tự khai.
/// </summary>
public class ClaimsPrincipalResolver(
    IHttpContextAccessor accessor, IRepository<UserPrincipal> mappings, IRepository<PrincipalEdge> edges, IRepository<Tenant> tenants, ITenantContext tenant) : IPrincipalResolver
{
    private const int MaxMappings = 500;
    private const int MaxEdges = 5000;

    public async Task<CallerIdentity> ResolveAsync(CancellationToken ct = default)
    {
        var user = accessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true || user.FindFirst("sub")?.Value is not { Length: > 0 } sub)
            return CallerIdentity.None;

        // Tenant bị khoá hoặc không tồn tại: coi như chưa xác thực, mọi truy cập đều bị từ chối.
        var tenantId = tenant.TenantId;
        if (!await tenants.AnyAsync(t => t.Id == tenantId && t.IsActive, ct))
            return CallerIdentity.None;

        var userKey = PrincipalNormalizer.Normalize(sub);
        var mapped = await mappings.ListAsync(m => m.UserKey == userKey, m => m.PrincipalCode, m => m.Id, 0, MaxMappings, ct);

        var direct = PrincipalNormalizer.NormalizeAll(
            [$"user:{userKey}", WellKnownPrincipals.Everyone, .. user.FindAll(KvClaims.Principal).Select(c => c.Value), .. mapped]);

        // Cây phân quyền của tenant: thành viên nhóm con đương nhiên thuộc nhóm cha.
        var tree = await edges.ListAsync(null, e => new { e.ChildPrincipal, e.ParentPrincipal }, e => e.Id, 0, MaxEdges, ct);
        var principals = PrincipalHierarchy.Expand(direct, tree.Select(e => (e.ChildPrincipal, e.ParentPrincipal)));
        return new CallerIdentity(userKey, principals.ToList(), user.HasClaim("role", KvClaims.AdminRole));
    }
}
