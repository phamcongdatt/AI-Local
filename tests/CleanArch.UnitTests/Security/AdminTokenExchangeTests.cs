using System.Security.Claims;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using CleanArch.WebAPI.Controllers;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CleanArch.UnitTests.Security;

/// <summary>Cổng đổi chữ ký HMAC lấy JWT quản trị tenant: mặc định tắt, tenant do khoá quyết định, token ngắn hạn và có nhật ký.</summary>
public sealed class AdminTokenExchangeTests : IDisposable
{
    private const long TenantA = 10;
    private const string KeyId = "timesheet-key";

    private readonly TestDb _db = new();

    public AdminTokenExchangeTests()
    {
        _db.Context.Tenants.Add(new Tenant { Id = TenantA, Code = "a", Name = "A" });
        _db.Context.SaveChanges();
    }

    private sealed class FakeResolver(string userKey) : IPrincipalResolver
    {
        public Task<CallerIdentity> ResolveAsync(CancellationToken ct = default) => Task.FromResult(new CallerIdentity(userKey, []));
    }

    private AuthOptions Opts(params string[] exchangeKeys) => new()
    {
        Jwt = new JwtOptions { Key = new string('k', 40) },
        SignedIdentity = new SignedIdentityOptions { AdminExchangeKeys = [.. exchangeKeys], AdminTokenMinutes = 20 }
    };

    private AdminTokenController Controller(AuthOptions opt, string keyId, string user, params string[] signedPrincipals)
    {
        var tenant = new FakeTenantContext(TenantA);
        var db = _db.New(tenant);
        var audit = new AuditRecorder(new EfRepository<AuditLog>(db), new UnitOfWork(db), TimeProvider.System);
        var o = Options.Create(opt);
        var claims = new List<Claim> { new("sub", user), new(KvClaims.Tenant, TenantA.ToString()) };
        claims.AddRange(signedPrincipals.Select(p => new Claim(KvClaims.Principal, p)));
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "SignedIdentity")) };
        http.Request.Headers[SignedIdentityAuthenticationHandler.KeyIdHeader] = keyId;
        return new AdminTokenController(new JwtTokenIssuer(o, TimeProvider.System), new FakeResolver(user), tenant, audit, o)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private static int StatusOf(IActionResult r) => r switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => 0
    };

    [Fact]
    public async Task KeyNotListed_IsForbidden_EvenWithAdminMarker()
    {
        var r = await Controller(Opts(), KeyId, "an", "user:an", AdminTokenController.AdminPrincipal).Exchange(default);

        Assert.Equal(403, StatusOf(r));
        Assert.Empty(await _db.New().AuditLogs.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task OrdinarySignedRequest_WithoutMarker_CannotGetToken()
    {
        var r = await Controller(Opts(KeyId), KeyId, "an", "user:an", "group:ke-toan").Exchange(default);

        Assert.Equal(403, StatusOf(r));
    }

    [Fact]
    public async Task AdminMarker_IssuesShortLivedAdminJwt_ForKeysTenant_WithoutMarkerInToken()
    {
        var before = DateTime.UtcNow;
        var r = await Controller(Opts(KeyId), KeyId, "an", "user:an", "group:ke-toan", AdminTokenController.AdminPrincipal).Exchange(default);

        var body = Assert.IsType<OkObjectResult>(r).Value!;
        var token = (string)body.GetType().GetProperty("token")!.GetValue(body)!;
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);

        Assert.Contains(jwt.Claims, c => c is { Type: "role", Value: KvClaims.AdminRole });
        Assert.DoesNotContain(jwt.Claims, c => c is { Type: "role", Value: KvClaims.SuperAdminRole });
        Assert.Equal(TenantA.ToString(), jwt.Claims.Single(c => c.Type == KvClaims.Tenant).Value);
        Assert.Equal("an", jwt.Subject);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == KvClaims.Scope);
        Assert.DoesNotContain(jwt.Claims, c => c is { Type: KvClaims.Principal, Value: AdminTokenController.AdminPrincipal });
        Assert.Contains(jwt.Claims, c => c is { Type: KvClaims.Principal, Value: "group:ke-toan" });
        Assert.InRange(jwt.ValidTo, before.AddMinutes(19), before.AddMinutes(21));
    }

    [Fact]
    public async Task DocApproverOnly_GetsNonAdminJwt()
    {
        var r = await Controller(Opts(KeyId), KeyId, "binh", "user:binh", "role:doc-approver").Exchange(default);

        var body = Assert.IsType<OkObjectResult>(r).Value!;
        var token = (string)body.GetType().GetProperty("token")!.GetValue(body)!;
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        Assert.DoesNotContain(jwt.Claims, c => c.Type == "role");
        Assert.Contains(jwt.Claims, c => c is { Type: KvClaims.Principal, Value: "role:doc-approver" });
    }

    [Fact]
    public async Task Exchange_IsWrittenToAuditLog_OfTheCallersTenant()
    {
        await Controller(Opts(KeyId), KeyId, "an", "user:an", AdminTokenController.AdminPrincipal).Exchange(default);

        var log = Assert.Single(await _db.New().AuditLogs.IgnoreQueryFilters().AsNoTracking().ToListAsync());
        Assert.Equal(AuditActions.AuthAdminToken, log.Action);
        Assert.Equal("an", log.UserKey);
        Assert.Equal(TenantA, log.TenantId);
    }

    public void Dispose() => _db.Dispose();
}
