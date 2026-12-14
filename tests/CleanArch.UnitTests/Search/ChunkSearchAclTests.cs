using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;

namespace CleanArch.UnitTests.Search;

/// <summary>Ca ACL T01–T05, T10 của SRS mục 4 trên cổng IChunkSearch thật (SQLite).</summary>
public class ChunkSearchAclTests
{
    private static readonly float[] V = [1, 0, 0];
    private static readonly string[] KeKoan = ["group:ke-toan"];

    private static async Task<List<long>> Hybrid(SearchHarness h, params string[] principals) =>
        (await h.Hybrid().SearchAsync("nghỉ phép năm", principals, SearchFilter.None, 10, default))
        .Select(x => x.DocumentId).Distinct().ToList();

    [Fact]
    public async Task T01_DocumentWithoutAcl_IsInvisibleToEveryone()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", [], ("nghỉ phép năm là 12 ngày", V));

        Assert.Empty(await Hybrid(h, "group:ke-toan", "user:nam", "role:giam-doc"));
    }

    [Fact]
    public async Task Admin_SeesDocumentWithoutAcl_OrWithOtherGroup_ButNotOldOrDeletedVersions()
    {
        using var h = new SearchHarness();
        var noAcl = await h.AddDocument("Không ACL", [], ("nghỉ phép năm là 12 ngày", V));
        var other = await h.AddDocument("Nhóm khác", KeKoan, ("nghỉ phép năm là 12 ngày", V));
        var old = await h.AddDocument("Bản cũ", KeKoan, ("nghỉ phép năm là 12 ngày", V));
        old.IsCurrent = false;
        await h.Ctx.SaveChangesAsync();

        var hits = await h.Hybrid().SearchAsync("nghỉ phép năm", ["user:admin"], new SearchFilter(AllDocuments: true), 10, default);

        Assert.Equal([noAcl.Id, other.Id], hits.Select(x => x.DocumentId).Distinct().Order().ToList());
    }

    [Fact]
    public async Task T02_MatchingGroup_Sees()
    {
        using var h = new SearchHarness();
        var d = await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));

        Assert.Equal([d.Id], await Hybrid(h, "group:ke-toan"));
    }

    [Fact]
    public async Task T03_DifferentGroup_DoesNotSee()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));

        Assert.Empty(await Hybrid(h, "group:kinh-doanh"));
    }

    [Fact]
    public async Task T04_OneOfManyPrincipalsMatches_Sees()
    {
        using var h = new SearchHarness();
        var d = await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));

        Assert.Equal([d.Id], await Hybrid(h, "group:kinh-doanh", "user:nam", "group:ke-toan"));
    }

    [Fact]
    public async Task T05_NoPrincipals_SeesNothing_AndDoesNotEvenCallEmbedder()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));
        var embedder = new FakeEmbedder();

        var hits = await h.Hybrid(embedder).SearchAsync("nghỉ phép năm", [], SearchFilter.None, 10, default);

        Assert.Empty(hits);
        Assert.Equal(0, embedder.Calls);
    }

    [Fact]
    public async Task T10_PrincipalCase_IsNormalized_ByQueryHandler()
    {
        using var h = new SearchHarness();
        var d = await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));
        var handler = new SearchQueryHandler(h.Hybrid(), h.Audit());

        var r = await handler.Handle(new SearchQuery("nghỉ phép năm", [" GROUP:Ke-Toan "]), default);

        Assert.Equal(d.Id, Assert.Single(r.Value!.Items).DocumentId);
    }

    [Fact]
    public async Task OldVersions_AreNeverReturned()
    {
        using var h = new SearchHarness();
        var old = await h.AddDocument("Bản cũ", KeKoan, ("nghỉ phép năm là 10 ngày", V));
        old.IsCurrent = false;
        await h.Ctx.SaveChangesAsync();
        var current = await h.AddDocument("Bản mới", KeKoan, ("nghỉ phép năm là 12 ngày", V));

        Assert.Equal([current.Id], await Hybrid(h, "group:ke-toan"));
    }

    [Fact]
    public async Task SoftDeletedDocument_IsNeverReturned()
    {
        using var h = new SearchHarness();
        var d = await h.AddDocument("Đã xoá", KeKoan, ("nghỉ phép năm là 12 ngày", V));
        d.IsDeleted = true;
        await h.Ctx.SaveChangesAsync();

        Assert.Empty(await Hybrid(h, "group:ke-toan"));
    }

    [Fact]
    public async Task Filter_ByMimeType_NarrowsResults()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", KeKoan, ("nghỉ phép năm là 12 ngày", V));

        var hits = await h.Hybrid().SearchAsync("nghỉ phép năm", KeKoan, new SearchFilter(MimeType: "application/pdf"), 10, default);

        Assert.Empty(hits);
    }
}
