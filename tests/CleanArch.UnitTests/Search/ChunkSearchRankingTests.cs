using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;

namespace CleanArch.UnitTests.Search;

public class ChunkSearchRankingTests
{
    private static readonly string[] P = ["group:a"];

    [Fact]
    public async Task Keyword_RanksChunkMatchingMoreTermsFirst()
    {
        using var h = new SearchHarness();
        await h.AddDocument("D", P, ("chỉ nói về nghỉ", [0, 1, 0]), ("nghỉ phép năm đầy đủ", [0, 0, 1]));

        var hits = await h.ChunkSearch.KeywordSearchAsync(P, ["nghỉ", "phép", "năm"], SearchFilter.None, 10);

        Assert.Equal([1, 0], hits.Select(x => x.Ordinal));
        Assert.True(hits[0].Score > hits[1].Score);
    }

    [Fact]
    public async Task Vector_ReturnsOnlyChunksAboveMinScore_OrderedByCosine()
    {
        using var h = new SearchHarness();
        await h.AddDocument("D", P, ("gần", [1, 0.1f, 0]), ("trực giao", [0, 1, 0]), ("giống hệt", [1, 0, 0]));

        var hits = await h.ChunkSearch.VectorSearchAsync(P, [1, 0, 0], SearchFilter.None, 10, minScore: 0.3f);

        Assert.Equal(["giống hệt", "gần"], hits.Select(x => x.Text));
        Assert.InRange(hits[0].Score, 0.999, 1.001);
    }

    [Fact]
    public async Task Vector_SkipsChunksWithDifferentDimension()
    {
        using var h = new SearchHarness();
        await h.AddDocument("D", P, ("lệch chiều", [1, 0]), ("đúng chiều", [1, 0, 0]));

        var hits = await h.ChunkSearch.VectorSearchAsync(P, [1, 0, 0], SearchFilter.None, 10, 0.3f);

        Assert.Equal("đúng chiều", Assert.Single(hits).Text);
    }

    [Fact]
    public async Task Hybrid_MergesBothSources_AndSurvivesEmbedderFailure()
    {
        using var h = new SearchHarness();
        await h.AddDocument("D", P, ("nghỉ phép năm", [0, 1, 0]), ("không liên quan từ khoá", [1, 0, 0]));

        var both = await h.Hybrid(new FakeEmbedder()).SearchAsync("nghỉ phép", P, SearchFilter.None, 10, default);
        var keywordOnly = await h.Hybrid(new FakeEmbedder(fail: true)).SearchAsync("nghỉ phép", P, SearchFilter.None, 10, default);

        Assert.Equal(2, both.Count);
        Assert.Equal("nghỉ phép năm", Assert.Single(keywordOnly).Text);
    }

    [Fact]
    public void Rrf_RewardsItemsPresentInBothLists()
    {
        var fused = ReciprocalRankFusion.Fuse([[1L, 2L, 3L], [3L, 4L]]);

        Assert.Equal(3, fused[0].Id); // hạng 3 và hạng 1
        Assert.Equal(1, fused[1].Id); // hạng 1 một danh sách
        Assert.Equal(4, fused.Count);
        Assert.Equal(1.0 / 63 + 1.0 / 61, fused[0].Score, 10);
    }

    [Fact]
    public async Task SearchQuery_Paginates()
    {
        using var h = new SearchHarness();
        await h.AddDocument("D", P, Enumerable.Range(0, 5).Select(i => ($"nghỉ phép số {i}", new float[] { 0, 1, 0 })).ToArray());
        var handler = new SearchQueryHandler(h.Hybrid(), h.Audit());

        var p1 = await handler.Handle(new SearchQuery("nghỉ phép", P, Page: 1, PageSize: 2), default);
        var p3 = await handler.Handle(new SearchQuery("nghỉ phép", P, Page: 3, PageSize: 2), default);

        Assert.Equal(5, p1.Value!.Total);
        Assert.Equal(2, p1.Value.Items.Count);
        Assert.Single(p3.Value!.Items);
    }

    [Theory]
    [InlineData("Quy định về NGHỈ phép là gì?", new[] { "quy", "định", "nghỉ", "phép" })]
    [InlineData("nghỉ nghỉ phép", new[] { "nghỉ", "phép" })]
    [InlineData("Lương tháng 10 của phòng IT là gì", new[] { "lương", "tháng", "10", "của", "phòng", "it" })]
    [InlineData("hi", new string[0])]
    public void Tokenize_DropsShortWords_Lowercases_AndDeduplicates(string input, string[] expected) =>
        Assert.Equal(expected, TextNormalizer.Tokenize(input));

    [Fact]
    public void RemoveDiacritics_HandlesVietnameseIncludingD() =>
        Assert.Equal("Dang nghi phep nam", TextNormalizer.RemoveDiacritics("Đang nghỉ phép năm"));
}
