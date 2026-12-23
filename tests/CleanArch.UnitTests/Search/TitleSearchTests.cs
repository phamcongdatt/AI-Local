using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.UnitTests.Search;

/// <summary>Người dùng thường hỏi theo tên tài liệu, không biết nội dung bên trong nên tiêu đề phải tìm được.</summary>
public class TitleSearchTests
{
    private static readonly string[] P = ["group:ke-toan"];

    [Theory]
    [InlineData("cho tôi thông tin về tài liệu BangLuong_Thang10")]
    [InlineData("bang luong")]
    public async Task KeywordSearch_MatchesDocumentTitle_EvenWhenTextDoesNotContainIt(string question)
    {
        using var h = new SearchHarness();
        await h.AddDocument("BangLuong_Thang10", P, ("Tổng quỹ 1.250.000.000 đồng cho 86 nhân sự", [1, 0, 0]));
        await h.AddDocument("HuongDan_VPN", P, ("Cách kết nối mạng riêng", [0, 1, 0]));

        var hits = await h.ChunkSearch.KeywordSearchAsync(P, TextNormalizer.Tokenize(question), SearchFilter.None, 10);

        Assert.Equal("BangLuong_Thang10", hits[0].DocumentTitle);
    }
}

public class GenericTermsAndDiversityTests
{
    private static readonly string[] P = ["role:all-staff"];

    [Fact]
    public void WithoutGenericTerms_DropsFillerWordsButKeepsTopic()
    {
        var terms = TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize("cho t thong tin ve luong"));
        Assert.Equal(["luong"], terms);
    }

    [Fact]
    public void WithoutGenericTerms_AllGeneric_KeepsOriginal()
    {
        var all = TextNormalizer.Tokenize("thông tin tài liệu");
        Assert.Equal(all, TextNormalizer.WithoutGenericTerms(all));
    }

    [Fact]
    public async Task Search_WithPerDocumentCap_ReturnsChunksFromSeveralDocuments()
    {
        using var h = new SearchHarness();
        await h.AddDocument("KeHoach", P, ("lương a", [1, 0, 0]), ("lương b", [1, 0, 0]), ("lương c", [1, 0, 0]), ("lương d", [1, 0, 0]));
        await h.AddDocument("BangLuong", P, ("lương tháng 10", [0, 1, 0]));
        await h.AddDocument("QuyChe", P, ("quy chế lương thưởng", [0, 0, 1]));

        var outcome = await h.Hybrid().SearchWithEvidenceAsync("lương", P, SearchFilter.None, 4, default, maxPerDocument: 2);

        Assert.Equal(3, outcome.Hits.Select(x => x.DocumentTitle).Distinct().Count());
        Assert.True(outcome.Hits.Count(x => x.DocumentTitle == "KeHoach") <= 2);
    }
}

public class WeakSemanticTests
{
    private static readonly string[] P = ["role:all-staff"];

    [Fact]
    public async Task Ask_KeepsSemanticOnlyChunksWhenKeywordHitsExist()
    {
        using var h = new SearchHarness();
        await h.AddDocument("BangLuong", P, ("lương tháng 10", [0, 1, 0]));
        await h.AddDocument("KeHoach", P, ("nội dung không liên quan", [0.866f, 0.5f, 0])); // cosine 0,5: chỉ na ná nghĩa

        var embedder = new FakeEmbedder(_ => [0, 1, 0]);
        var plain = await h.Hybrid(embedder).SearchWithEvidenceAsync("lương", P, SearchFilter.None, 5, default);
        var filtered = await h.Hybrid(embedder).SearchWithEvidenceAsync("lương", P, SearchFilter.None, 5, default, forAnswer: true);

        Assert.Equal(2, plain.Hits.Count);
        Assert.Equal(["BangLuong", "KeHoach"], filtered.Hits.Select(x => x.DocumentTitle));
    }
}
