using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Security;

/// <summary>Loại principal tuỳ ý và cây phân quyền cha–con theo tenant.</summary>
public class PrincipalHierarchyTests : IDisposable
{
    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("department:finance")]
    [InlineData("org-unit:hn.ke-toan")]
    [InlineData("Group:Ke-Toan")]
    public void CustomPrincipalTypes_AreAccepted(string principal) => Assert.True(PrincipalNormalizer.IsValid(principal));

    [Theory]
    [InlineData("ke-toan")]
    [InlineData("1abc:x")]
    [InlineData(":x")]
    [InlineData("group:")]
    [InlineData("group: x")]
    public void MalformedPrincipals_AreRejected(string principal) => Assert.False(PrincipalNormalizer.IsValid(principal));

    [Fact]
    public void Expand_AddsAllAncestors_AndIgnoresUnrelatedBranches()
    {
        (string, string)[] edges = [("group:hn", "group:mien-bac"), ("group:mien-bac", "group:toan-quoc"), ("group:hcm", "group:mien-nam")];

        var result = PrincipalHierarchy.Expand(["user:nam", "group:hn"], edges);

        Assert.Equivalent(new[] { "user:nam", "group:hn", "group:mien-bac", "group:toan-quoc" }, result);
    }

    [Fact]
    public void Expand_WithCycle_Terminates()
    {
        (string, string)[] edges = [("group:a", "group:b"), ("group:b", "group:a")];

        Assert.Equivalent(new[] { "group:a", "group:b" }, PrincipalHierarchy.Expand(["group:a"], edges));
    }

    [Fact]
    public void Expand_ChainLongerThanMaxDepth_IsCapped()
    {
        var edges = Enumerable.Range(0, 50).Select(i => ($"group:g{i}", $"group:g{i + 1}")).ToList();

        var result = PrincipalHierarchy.Expand(["group:g0"], edges);

        Assert.Equal(PrincipalHierarchy.MaxDepth + 1, result.Count);
    }

    [Fact]
    public void HasCycle_DetectsLoops_ButNotDiamonds()
    {
        Assert.True(PrincipalHierarchy.HasCycle([("a:1", "a:2"), ("a:2", "a:3"), ("a:3", "a:1")]));
        Assert.False(PrincipalHierarchy.HasCycle([("a:1", "a:2"), ("a:1", "a:3"), ("a:2", "a:4"), ("a:3", "a:4")]));
    }

    [Fact]
    public async Task Replace_NormalizesDedupesAndReplacesWholeTree()
    {
        var handler = new ReplacePrincipalEdgesCommandHandler(new EfRepository<PrincipalEdge>(_db.Context), new EfRepository<PrincipalNode>(_db.Context), new UnitOfWork(_db.Context));
        _db.Context.PrincipalEdges.Add(new PrincipalEdge { ChildPrincipal = "group:cu", ParentPrincipal = "group:cu-cha", TenantId = 1 });
        await _db.Context.SaveChangesAsync();

        var r = await handler.Handle(new ReplacePrincipalEdgesCommand(
            [new("Group:HN", "group:Mien-Bac"), new("group:hn", "group:mien-bac")]), default);

        Assert.True(r.IsSuccess);
        Assert.Equal([new PrincipalEdgeDto("group:hn", "group:mien-bac")], r.Value);
        Assert.Equal(["group:hn"], _db.Context.PrincipalEdges.Select(e => e.ChildPrincipal).ToList());
    }

    [Fact]
    public async Task Replace_RejectsSelfParentAndCycles()
    {
        var handler = new ReplacePrincipalEdgesCommandHandler(new EfRepository<PrincipalEdge>(_db.Context), new EfRepository<PrincipalNode>(_db.Context), new UnitOfWork(_db.Context));

        Assert.False((await handler.Handle(new ReplacePrincipalEdgesCommand([new("group:a", "group:a")]), default)).IsSuccess);
        Assert.False((await handler.Handle(new ReplacePrincipalEdgesCommand([new("group:a", "group:b"), new("group:b", "group:a")]), default)).IsSuccess);
        Assert.Empty(_db.Context.PrincipalEdges);
    }

    [Fact]
    public async Task Edges_AreIsolatedPerTenant_AndReplaceOnlyTouchesOwnTenant()
    {
        _db.Context.Tenants.AddRange(new Tenant { Id = 10, Code = "a", Name = "A" }, new Tenant { Id = 20, Code = "b", Name = "B" });
        _db.Context.PrincipalEdges.AddRange(
            new PrincipalEdge { ChildPrincipal = "group:x", ParentPrincipal = "group:y", TenantId = 10 },
            new PrincipalEdge { ChildPrincipal = "group:x", ParentPrincipal = "group:z", TenantId = 20 });
        await _db.Context.SaveChangesAsync();

        var db = _db.New(new FakeTenantContext(10));
        var list = await new ListPrincipalEdgesQueryHandler(new EfRepository<PrincipalEdge>(db)).Handle(new ListPrincipalEdgesQuery(), default);
        Assert.Equal([new PrincipalEdgeDto("group:x", "group:y")], list.Value);

        await new ReplacePrincipalEdgesCommandHandler(new EfRepository<PrincipalEdge>(db), new EfRepository<PrincipalNode>(db), new UnitOfWork(db))
            .Handle(new ReplacePrincipalEdgesCommand([]), default);

        var remaining = _db.Context.PrincipalEdges.Single();
        Assert.Equal(20, remaining.TenantId); // cây của tenant kia còn nguyên
    }
}
