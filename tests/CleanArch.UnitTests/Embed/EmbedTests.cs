using System.Security.Claims;
using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Embed;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Http;

namespace CleanArch.UnitTests.Embed;

public class EmbedTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;
    private readonly TestDb _db = new();

    public EmbedTests()
    {
        _db.Context.Tenants.AddRange(
            new Tenant { Id = TenantA, Code = "a", Name = "A" },
            new Tenant { Id = TenantB, Code = "b", Name = "B", IsActive = false });
        _db.Context.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private EmbedOriginsHandlers Handlers()
    {
        var db = _db.New();
        return new EmbedOriginsHandlers(new EfRepository<Tenant>(db), new EfRepository<TenantEmbedOrigin>(db), new UnitOfWork(db));
    }

    [Theory]
    [InlineData("https://ERP.congty.vn", "https://erp.congty.vn")]
    [InlineData("https://erp.congty.vn/", "https://erp.congty.vn")]
    [InlineData("http://localhost:4300", "http://localhost:4300")]
    public void Origin_Valid_IsNormalized(string input, string expected)
    {
        Assert.True(EmbedOrigin.TryNormalize(input, out var origin));
        Assert.Equal(expected, origin);
    }

    [Theory]
    [InlineData("")]
    [InlineData("erp.congty.vn")]
    [InlineData("https://*.congty.vn")]
    [InlineData("https://erp.congty.vn/trang")]
    [InlineData("https://erp.congty.vn?x=1")]
    [InlineData("ftp://erp.congty.vn")]
    [InlineData("javascript:alert(1)")]
    public void Origin_Invalid_IsRejected(string input) => Assert.False(EmbedOrigin.TryNormalize(input, out _));

    [Fact]
    public void Validator_RejectsBadOrigin()
    {
        var r = new ReplaceEmbedOriginsCommandValidator().Validate(new ReplaceEmbedOriginsCommand(TenantA, ["https://ok.vn", "https://*.vn"]));
        Assert.False(r.IsValid);
    }

    [Fact]
    public async Task Replace_StoresNormalizedDistinct_AndSecondReplaceOverwrites()
    {
        var first = await Handlers().Handle(new ReplaceEmbedOriginsCommand(TenantA, ["https://B.vn", "https://a.vn/", "https://a.vn"]), default);
        Assert.Equal(["https://a.vn", "https://b.vn"], first.Value);

        await Handlers().Handle(new ReplaceEmbedOriginsCommand(TenantA, ["https://a.vn"]), default);
        var listed = await Handlers().Handle(new ListEmbedOriginsQuery(TenantA), default);
        Assert.Equal(["https://a.vn"], listed.Value);
    }

    [Fact]
    public async Task Replace_UnknownTenant_Fails()
    {
        var r = await Handlers().Handle(new ReplaceEmbedOriginsCommand(999, ["https://a.vn"]), default);
        Assert.False(r.IsSuccess);
        Assert.Equal(EmbedOriginsHandlers.TenantNotFound, r.Error);
    }

    [Fact]
    public async Task FrameAncestors_AreScopedToTenant_AndInactiveOrUnknownTenantGetsNone()
    {
        await Handlers().Handle(new ReplaceEmbedOriginsCommand(TenantA, ["https://a.vn"]), default);
        await Handlers().Handle(new ReplaceEmbedOriginsCommand(TenantB, ["https://b.vn"]), default);

        Assert.Equal(["https://a.vn"], await Handlers().Handle(new GetEmbedFrameAncestorsQuery("A"), default));
        Assert.Empty(await Handlers().Handle(new GetEmbedFrameAncestorsQuery("b"), default)); // tenant khoá
        Assert.Empty(await Handlers().Handle(new GetEmbedFrameAncestorsQuery("khong-co"), default));
    }

    private static async Task<int> CallScope(string path, bool embedToken)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Response.Body = new MemoryStream();
        var claims = new List<Claim> { new("sub", "nam") };
        if (embedToken) claims.Add(new Claim(KvClaims.Scope, KvClaims.EmbedScope));
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var reached = false;
        await new EmbedScopeMiddleware(_ => { reached = true; return Task.CompletedTask; }).InvokeAsync(ctx);
        return reached ? 200 : ctx.Response.StatusCode;
    }

    [Theory]
    [InlineData("/api/ask/stream")]
    [InlineData("/api/search")]
    [InlineData("/api/chats")]
    [InlineData("/api/chats/5")]
    [InlineData("/api/documents/12/file")]
    [InlineData("/api/documents/tree")]
    public async Task EmbedToken_AllowedPaths_PassThrough(string path) => Assert.Equal(200, await CallScope(path, embedToken: true));

    [Theory]
    [InlineData("/api/connectors")]
    [InlineData("/api/tenants")]
    [InlineData("/api/documents")]
    [InlineData("/api/documents/12")]
    [InlineData("/api/documents/tree/1")]
    [InlineData("/api/acl/principal-edges")]
    [InlineData("/api/audit")]
    [InlineData("/api/embed/token")]
    [InlineData("/api/asking")]
    public async Task EmbedToken_OtherPaths_Forbidden(string path) => Assert.Equal(403, await CallScope(path, embedToken: true));

    [Fact]
    public async Task NormalToken_IsNotRestricted() => Assert.Equal(200, await CallScope("/api/connectors", embedToken: false));
}
