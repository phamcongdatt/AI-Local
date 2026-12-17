using System.Security.Claims;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Folders;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Folders;

/// <summary>Kho/thư mục/chia sẻ không vượt ranh giới tenant; principal all:tenant do bộ phân giải tự cấp cho người đã đăng nhập.</summary>
public sealed class LibraryTenantIsolationTests : IDisposable
{
    private const long TenantA = 10, TenantB = 20;

    private readonly TestDb _db = new();
    private readonly long _docB, _folderB;

    public LibraryTenantIsolationTests()
    {
        _db.Context.Tenants.AddRange(new Tenant { Id = TenantA, Code = "a", Name = "A" }, new Tenant { Id = TenantB, Code = "b", Name = "B" });
        _db.Context.Connectors.AddRange(
            new Connector { Name = "A", Type = ConnectorType.Manual, TenantId = TenantA },
            new Connector { Name = "B", Type = ConnectorType.Manual, TenantId = TenantB });
        _db.Context.SaveChanges();

        var folderB = new Folder { Name = "Kho B", TenantId = TenantB };
        var docB = new Document
        {
            ConnectorId = _db.Context.Connectors.Single(c => c.TenantId == TenantB).Id, TenantId = TenantB, Title = "Của B",
            ContentHash = "b".PadLeft(64, '0'), FilePath = "x", MimeType = FileTypes.Text, Status = DocumentStatus.Done, Folder = folderB,
            Acls = [new DocumentAcl { Principal = "user:an" }]
        };
        _db.Context.Documents.Add(docB);
        _db.Context.Folders.Add(new Folder { Name = "Kho A", TenantId = TenantA });
        _db.Context.SaveChanges();
        (_docB, _folderB) = (docB.Id, folderB.Id);
    }

    public void Dispose() => _db.Dispose();

    private AppDbContext As(long tenantId) => _db.New(new FakeTenantContext(tenantId));

    [Fact]
    public async Task Tree_OnlyShowsOwnTenant_EvenForAdmin()
    {
        var db = As(TenantA);
        var handler = new GetLibraryTreeQueryHandler(new EfRepository<Folder>(db), new EfRepository<FolderAcl>(db), new EfRepository<Document>(db));

        var tree = (await handler.Handle(new GetLibraryTreeQuery([], IsAdmin: true), default)).Value!;

        Assert.Equal(["Kho A"], tree.Folders.Select(f => f.Name));
        Assert.Empty(tree.Documents);
    }

    [Fact]
    public async Task Share_DocumentOfAnotherTenant_IsNotFound_AndUntouched()
    {
        var db = As(TenantA);
        var handler = new ShareDocumentCommandHandler(new EfRepository<Document>(db), new EfRepository<DocumentAcl>(db), new UnitOfWork(db));

        var r = await handler.Handle(new ShareDocumentCommand(["user:an"], DocumentId: _docB), default);

        Assert.Equal(FolderErrors.DocumentNotFound, r.Error);
        Assert.Equal(1, await _db.New().DocumentAcls.CountAsync(a => a.DocumentId == _docB));
    }

    [Fact]
    public async Task SetFolderAcl_FolderOfAnotherTenant_IsNotFound_AndMove_IntoItIsRejected()
    {
        var db = As(TenantA);
        var service = new FolderService(new EfRepository<Folder>(db), new EfRepository<FolderAcl>(db), new EfRepository<Document>(db),
            new EfRepository<DocumentAcl>(db), new UnitOfWork(db));

        var acl = await new SetFolderAclCommandHandler(new EfRepository<Folder>(db), new EfRepository<Connector>(db), service)
            .Handle(new SetFolderAclCommand(["dept:a"], FolderId: _folderB), default);

        Assert.Equal(FolderErrors.NotFound, acl.Error);
        Assert.Equal(0, await _db.New().FolderAcls.CountAsync());
    }

    [Fact]
    public async Task Resolver_AddsEveryone_ToAuthenticatedCallers_OfActiveTenant_AndNobodyElse()
    {
        ClaimsPrincipal User(bool authenticated) =>
            new(new ClaimsIdentity([new Claim("sub", "an")], authenticated ? "Bearer" : null));

        async Task<CallerIdentity> Resolve(bool authenticated, long tenantId)
        {
            var db = As(tenantId);
            var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = User(authenticated) } };
            return await new ClaimsPrincipalResolver(accessor, new EfRepository<UserPrincipal>(db), new EfRepository<PrincipalEdge>(db),
                new EfRepository<Tenant>(db), new FakeTenantContext(tenantId)).ResolveAsync();
        }

        Assert.Contains(WellKnownPrincipals.Everyone, (await Resolve(true, TenantA)).Principals);
        Assert.Contains("user:an", (await Resolve(true, TenantA)).Principals);
        Assert.Empty((await Resolve(false, TenantA)).Principals);
        Assert.Empty((await Resolve(true, 999)).Principals);
    }
}
