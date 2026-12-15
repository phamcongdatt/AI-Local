using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Security;

/// <summary>Phòng ban: quyền đi xuống (cha thấy con, con/ngang cấp không thấy cha) và cây tài liệu theo quyền.</summary>
public class DepartmentTreeTests : IDisposable
{
    // Công ty → Kế toán → Kế toán thuế ; Công ty → Nhân sự
    private static readonly (string Child, string Parent)[] Org =
    [
        ("dept:ke-toan", "dept:cong-ty"), ("dept:ke-toan-thue", "dept:ke-toan"), ("dept:nhan-su", "dept:cong-ty"),
    ];

    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("dept:cong-ty", new[] { "dept:cong-ty", "dept:ke-toan", "dept:ke-toan-thue", "dept:nhan-su" })]
    [InlineData("dept:ke-toan", new[] { "dept:ke-toan", "dept:ke-toan-thue" })]
    [InlineData("dept:ke-toan-thue", new[] { "dept:ke-toan-thue" })]
    [InlineData("dept:nhan-su", new[] { "dept:nhan-su" })]
    public void Dept_InheritsDownwardOnly(string member, string[] expected) =>
        Assert.Equivalent(expected, PrincipalHierarchy.Expand([member], Org));

    [Fact]
    public void Groups_StillInheritUpward_WhileDeptGoesDown()
    {
        (string, string)[] edges = [("group:hn", "group:mien-bac"), ("dept:a", "dept:b")];

        Assert.Equivalent(new[] { "group:hn", "group:mien-bac" }, PrincipalHierarchy.Expand(["group:hn"], edges));
        Assert.Equivalent(new[] { "dept:b", "dept:a" }, PrincipalHierarchy.Expand(["dept:b"], edges));
    }

    private void Seed()
    {
        var connector = _db.Context.Connectors.First(c => c.TenantId == 1).Id;

        void Doc(string title, params string[] acl) => _db.Context.Documents.Add(new Document
        {
            ConnectorId = connector, TenantId = 1, Title = title, ContentHash = title.PadLeft(64, '0')[..64], FilePath = "x",
            MimeType = FileTypes.Text, Status = DocumentStatus.Done, Acls = acl.Select(p => new DocumentAcl { Principal = p }).ToList(),
        });
        Doc("Quy chế công ty", "dept:cong-ty");
        Doc("Báo cáo kế toán", "dept:ke-toan");
        Doc("Tờ khai thuế", "dept:ke-toan-thue");
        Doc("Bảng lương nhân sự", "dept:nhan-su");
        Doc("Ghi chú riêng", "user:nam");
        _db.Context.PrincipalEdges.AddRange(Org.Select(e => new PrincipalEdge { ChildPrincipal = e.Child, ParentPrincipal = e.Parent, TenantId = 1 }));
        _db.Context.PrincipalNodes.Add(new PrincipalNode { Principal = "dept:ke-toan", DisplayName = "Phòng Kế toán", TenantId = 1 });
        _db.Context.SaveChanges();
    }

    private async Task<CleanArch.Application.UseCases.Documents.DTOs.DocumentTreeDto> TreeFor(string member, bool admin = false)
    {
        Seed();
        var db = _db.New(new FakeTenantContext(1));
        var principals = admin ? [] : PrincipalHierarchy.Expand([member], Org);
        var handler = new GetDocumentTreeQueryHandler(
            new EfRepository<Document>(db), new EfRepository<PrincipalEdge>(db), new EfRepository<PrincipalNode>(db));
        return (await handler.Handle(new GetDocumentTreeQuery(principals, admin), default)).Value!;
    }

    [Fact]
    public async Task Admin_SeesEveryDeptAndDocument()
    {
        var tree = await TreeFor("", admin: true);

        Assert.Equal(4, tree.Nodes.Count);
        Assert.Equal(5, tree.Documents.Count);
        Assert.Null(tree.Nodes.Single(n => n.Principal == "dept:cong-ty").ParentPrincipal);
        Assert.Equal("dept:ke-toan", tree.Nodes.Single(n => n.Principal == "dept:ke-toan-thue").ParentPrincipal);
    }

    [Fact]
    public async Task ParentDept_SeesChildBranch_ButNotSiblingOrParent()
    {
        var tree = await TreeFor("dept:ke-toan");

        Assert.Equivalent(new[] { "dept:ke-toan", "dept:ke-toan-thue" }, tree.Nodes.Select(n => n.Principal));
        Assert.Equivalent(new[] { "Báo cáo kế toán", "Tờ khai thuế" }, tree.Documents.Select(d => d.Title));
        Assert.Null(tree.Nodes.Single(n => n.Principal == "dept:ke-toan").ParentPrincipal); // phòng cha bị ẩn → là gốc
        Assert.Equal("Phòng Kế toán", tree.Nodes.Single(n => n.Principal == "dept:ke-toan").Name);
        Assert.Equal("ke-toan-thue", tree.Nodes.Single(n => n.Principal == "dept:ke-toan-thue").Name); // chưa có tên → dùng mã
    }

    [Fact]
    public async Task ChildDept_DoesNotSeeParentOrSiblingDocuments()
    {
        var tree = await TreeFor("dept:ke-toan-thue");

        Assert.Equal(["dept:ke-toan-thue"], tree.Nodes.Select(n => n.Principal));
        Assert.Equal(["Tờ khai thuế"], tree.Documents.Select(d => d.Title));
    }

    [Fact]
    public async Task DocumentWithoutDept_ShownUngroupedOnlyToItsOwner()
    {
        var owner = await TreeFor("user:nam");
        Assert.Equal(["Ghi chú riêng"], owner.Documents.Select(d => d.Title));
        Assert.Empty(owner.Documents.Single().Departments);
    }

    [Fact]
    public async Task Replace_StoresNodeNames_AndKeepsThemWhenNodesOmitted()
    {
        var handler = new ReplacePrincipalEdgesCommandHandler(
            new EfRepository<PrincipalEdge>(_db.Context), new EfRepository<PrincipalNode>(_db.Context), new UnitOfWork(_db.Context));

        await handler.Handle(new ReplacePrincipalEdgesCommand([new("dept:a", "dept:b")], [new("Dept:A", "Phòng A")]), default);
        await handler.Handle(new ReplacePrincipalEdgesCommand([new("dept:a", "dept:b")]), default); // không gửi Nodes

        var node = Assert.Single(_db.Context.PrincipalNodes);
        Assert.Equal(("dept:a", "Phòng A"), (node.Principal, node.DisplayName));
    }
}
