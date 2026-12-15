using CleanArch.Application.UseCases.Acl;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Security;

public class UserPrincipalTests
{
    private static (ReplaceUserPrincipalsCommandHandler Replace, GetUserPrincipalsQueryHandler Get, TestDb Db) Create()
    {
        var db = new TestDb();
        var repo = new EfRepository<UserPrincipal>(db.Context);
        return (new ReplaceUserPrincipalsCommandHandler(repo, new UnitOfWork(db.Context)), new GetUserPrincipalsQueryHandler(repo), db);
    }

    [Fact]
    public async Task Replace_NormalizesAndReplacesWholeSet()
    {
        var (replace, get, db) = Create();
        using var _ = db;

        await replace.Handle(new ReplaceUserPrincipalsCommand("Lan", ["GROUP:Ke-Toan", "role:all-staff"]), default);
        await replace.Handle(new ReplaceUserPrincipalsCommand("lan", ["group:ke-toan", "group:ke-toan", "group:it"]), default);

        var r = await get.Handle(new GetUserPrincipalsQuery("LAN"), default);
        var lan = Assert.Single(r.Value!);
        Assert.Equal("lan", lan.UserKey);
        Assert.Equal(["group:it", "group:ke-toan"], lan.Principals);
    }

    [Fact]
    public async Task List_GroupsByUser_AndEmptyReplaceRemovesUser()
    {
        var (replace, get, db) = Create();
        using var _ = db;
        await replace.Handle(new ReplaceUserPrincipalsCommand("an", ["role:all-staff"]), default);
        await replace.Handle(new ReplaceUserPrincipalsCommand("nam", ["group:kinh-doanh"]), default);
        await replace.Handle(new ReplaceUserPrincipalsCommand("an", []), default);

        var r = await get.Handle(new GetUserPrincipalsQuery(), default);

        Assert.Equal(["nam"], r.Value!.Select(u => u.UserKey));
    }

    [Theory]
    [InlineData("an", "ke-toan")]
    [InlineData("an", "Team X:y")]
    [InlineData("co khoang trang", "group:a")]
    [InlineData("a:b", "group:a")]
    [InlineData("", "group:a")]
    public async Task Replace_InvalidInput_FailsValidation(string userKey, string principal)
    {
        var validator = new ReplaceUserPrincipalsCommandValidator();

        Assert.False((await validator.ValidateAsync(new ReplaceUserPrincipalsCommand(userKey, [principal]))).IsValid);
    }
}
