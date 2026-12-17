using System.Security.Claims;
using CleanArch.Application;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using CleanArch.WebAPI.Controllers;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CleanArch.UnitTests.Security;

/// <summary>API quản lý tenant bằng HMAC (/api/external): mặc định tắt, tenant do khoá quyết định, duyệt thùng rác đòi người duyệt, có nhật ký.</summary>
public sealed class TenantAdminApiTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;
    private const string KeyId = "timesheet-key";

    private readonly TestDb _db = new();
    private readonly long _docA, _docB;

    public TenantAdminApiTests()
    {
        _db.Context.Tenants.AddRange(new Tenant { Id = TenantA, Code = "a", Name = "A" }, new Tenant { Id = TenantB, Code = "b", Name = "B" });
        _db.Context.Connectors.AddRange(
            new Connector { Name = "A", Type = ConnectorType.Manual, TenantId = TenantA },
            new Connector { Name = "B", Type = ConnectorType.Manual, TenantId = TenantB });
        _db.Context.SaveChanges();
        _docA = Add("Tài liệu A", TenantA);
        _docB = Add("Tài liệu B", TenantB);
        _db.Context.AuditLogs.AddRange(
            new AuditLog { UserKey = "an", Action = AuditActions.DocumentUpload, At = DateTime.UtcNow, TenantId = TenantA },
            new AuditLog { UserKey = "bao", Action = AuditActions.DocumentUpload, At = DateTime.UtcNow, TenantId = TenantB });
        _db.Context.PrincipalEdges.AddRange(
            new PrincipalEdge { ChildPrincipal = "user:an", ParentPrincipal = "group:a", TenantId = TenantA },
            new PrincipalEdge { ChildPrincipal = "user:bao", ParentPrincipal = "group:b", TenantId = TenantB });
        _db.Context.SaveChanges();
    }

    private long Add(string title, long tenantId)
    {
        var d = new Document
        {
            ConnectorId = _db.Context.Connectors.Single(c => c.TenantId == tenantId).Id, TenantId = tenantId, Title = title,
            ContentHash = title.PadLeft(64, '0')[..64], FilePath = $"x/{tenantId}/{title}", MimeType = "text/plain", Status = DocumentStatus.Done
        };
        _db.Context.Documents.Add(d);
        _db.Context.SaveChanges();
        return d.Id;
    }

    private static AuthOptions Opts(params string[] tenantKeys) => new()
    {
        Jwt = new JwtOptions { Key = new string('k', 40) },
        SignedIdentity = new SignedIdentityOptions { TenantApiKeys = [.. tenantKeys] }
    };

    private sealed class FakeResolver(string userKey, IReadOnlyCollection<string> principals) : IPrincipalResolver
    {
        public Task<CallerIdentity> ResolveAsync(CancellationToken ct = default) => Task.FromResult(new CallerIdentity(userKey, principals));
    }

    private (TenantAdminApiController Controller, ActionExecutingContext Ctx, ServiceProvider Sp) Build(
        AuthOptions opt, long tenantId, string user, params string[] principals)
    {
        var tenant = new FakeTenantContext(tenantId);
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddSingleton<ITenantContext>(tenant);
        services.AddScoped(_ => _db.New(tenant));
        services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IDocumentTrashStore, DocumentTrashStore>();
        services.AddScoped<IPrincipalResolver>(_ => new FakeResolver(user, [.. principals]));
        var sp = services.BuildServiceProvider();

        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user)], "SignedIdentity")),
            RequestServices = sp
        };
        http.Request.Headers[SignedIdentityAuthenticationHandler.KeyIdHeader] = KeyId;
        var controller = new TenantAdminApiController(sp.GetRequiredService<ISender>(), sp.GetRequiredService<IPrincipalResolver>(),
            sp.GetRequiredService<AuditRecorder>(), Options.Create(opt))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        var ctx = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), controller);
        return (controller, ctx, sp);
    }

    /// <summary>Chạy bộ lọc của controller (khoá được bật, danh tính hợp lệ); trả IActionResult nếu bị chặn, null nếu cho qua.</summary>
    private static async Task<IActionResult?> Gate(TenantAdminApiController c, ActionExecutingContext ctx)
    {
        await ((IAsyncActionFilter)c).OnActionExecutionAsync(ctx, () => Task.FromResult(new ActionExecutedContext(ctx, [], c)));
        return ctx.Result;
    }

    private static int StatusOf(IActionResult r) => r switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => 0
    };

    [Fact]
    public async Task KeyNotListed_IsForbidden()
    {
        var (c, ctx, _) = Build(Opts(), TenantA, "an");

        Assert.Equal(403, StatusOf((await Gate(c, ctx))!));
    }

    [Fact]
    public async Task ListedKey_PassesGate()
    {
        var (c, ctx, _) = Build(Opts(KeyId), TenantA, "an");

        Assert.Null(await Gate(c, ctx));
    }

    [Fact]
    public async Task Anonymous_IsUnauthorized()
    {
        var (c, ctx, _) = Build(Opts(KeyId), TenantA, CallerIdentity.Anonymous);

        Assert.Equal(401, StatusOf((await Gate(c, ctx))!));
    }

    [Fact]
    public async Task ListDocuments_ReturnsOnlyKeysTenant()
    {
        var (c, _, _) = Build(Opts(KeyId), TenantA, "an");

        var body = Assert.IsType<OkObjectResult>(await c.List(null, null, null, 1, 20, default)).Value!;
        var items = ((System.Collections.IEnumerable)body.GetType().GetProperty("Items")!.GetValue(body)!).Cast<object>().ToList();
        var titles = items.Select(i => (string)i.GetType().GetProperty("Title")!.GetValue(i)!).ToList();
        Assert.Equal(["Tài liệu A"], titles);
    }

    [Fact]
    public async Task GetDocument_OfOtherTenant_IsNotFound()
    {
        var (c, _, _) = Build(Opts(KeyId), TenantA, "an");

        Assert.Equal(404, StatusOf(await c.Get(_docB, default)));
        Assert.Equal(200, StatusOf(await c.Get(_docA, default)));
    }

    [Fact]
    public async Task Audit_AndPrincipalEdges_AreScopedToKeysTenant()
    {
        var (c, _, _) = Build(Opts(KeyId), TenantA, "an");

        var audit = Assert.IsType<OkObjectResult>(await c.Audit(null, null, null, null, 1, 50, default)).Value!;
        var users = ((System.Collections.IEnumerable)audit.GetType().GetProperty("Items")!.GetValue(audit)!).Cast<object>()
            .Select(i => (string)i.GetType().GetProperty("UserKey")!.GetValue(i)!).ToList();
        Assert.Equal(["an"], users);

        var edges = Assert.IsType<OkObjectResult>(await c.PrincipalEdges(default)).Value as System.Collections.IEnumerable;
        Assert.Single(edges!.Cast<object>());
    }

    /// <summary>Đưa tài liệu vào thùng rác như khi connector xoá (không qua API external, vì API external không có xoá hay duyệt).</summary>
    private async Task TrashDocAsync(long id)
    {
        var db = _db.New(new FakeTenantContext(TenantA));
        var docs = new EfRepository<Document>(db);
        var d = await docs.GetByIdAsync(id, default);
        d!.IsCurrent = false;
        d.TrashedBy = "connector:1";
        d.TrashedAt = DateTime.UtcNow;
        d.PurgeAt = DateTime.UtcNow.AddDays(30);
        docs.Remove(d);
        await new UnitOfWork(db).SaveChangesAsync(default);
    }

    [Fact]
    public async Task Trash_ListAndRestore_WorkForEnabledKey_AndAreAudited()
    {
        await TrashDocAsync(_docA);
        var (c, _, _) = Build(Opts(KeyId), TenantA, "an", "user:an");

        var list = Assert.IsType<OkObjectResult>(await c.Trash(default)).Value!;
        var trashed = ((System.Collections.IEnumerable)list.GetType().GetProperty("Trashed")!.GetValue(list)!).Cast<object>().ToList();
        Assert.Single(trashed);

        Assert.Equal(204, StatusOf(await c.Restore(_docA, default)));
        var doc = await _db.New().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == _docA);
        Assert.False(doc.IsDeleted);
        Assert.True(doc.IsCurrent);

        var log = await _db.New().AuditLogs.IgnoreQueryFilters().AsNoTracking().SingleAsync(l => l.Action == AuditActions.DocumentRestore);
        Assert.Equal($"api:{KeyId}", log.Query);
        Assert.Equal("an", log.UserKey);
    }

    [Fact]
    public void ExternalApi_HasNoRequestApproveOrRejectEndpoints()
    {
        var names = typeof(TenantAdminApiController).GetMethods().Select(m => m.Name).ToList();

        Assert.DoesNotContain("RequestTrash", names);
        Assert.DoesNotContain("ApproveTrash", names);
        Assert.DoesNotContain("RejectTrash", names);
    }

    [Fact]
    public async Task Restore_DocumentOfOtherTenant_IsNotFound_AndUntouched()
    {
        var (c, _, _) = Build(Opts(KeyId), TenantA, "an", "user:an");

        Assert.Equal(404, StatusOf(await c.Restore(_docB, default)));
        Assert.False((await _db.New().Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == _docB)).IsDeleted);
    }

    public void Dispose() => _db.Dispose();
}
