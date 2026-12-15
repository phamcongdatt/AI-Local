using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.UnitTests.Search;

/// <summary>Số lẻ một ký tự ("hsk 3") không được mất khi tìm từ khoá, vì tài liệu thường viết liền ("HSK3").</summary>
public class SingleDigitTermTests
{
    private static readonly string[] P = ["group:ke-toan"];

    [Theory]
    [InlineData("tôi muốn hỏi về tài liệu hsk 3", "hsk3")]
    [InlineData("Điều 5 quy chế", "điều5")]
    public void JoinSingleDigits_JoinsWordWithFollowingSingleDigit(string text, string expected) =>
        Assert.Contains(expected, TextNormalizer.JoinSingleDigits(text));

    [Theory]
    [InlineData("lương tháng 10 phòng IT")]
    [InlineData("hsk3")]
    [InlineData("quy trình nghỉ phép")]
    public void JoinSingleDigits_IgnoresMultiDigitOrAlreadyJoined(string text) =>
        Assert.Empty(TextNormalizer.JoinSingleDigits(text));

    [Fact]
    public void WithoutGenericTerms_DropsAskingWordHoi() =>
        Assert.Equal(["hsk"], TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize("tôi muốn hỏi về tài liệu hsk")));

    [Fact]
    public async Task Search_HskWithSpaceDigit_RanksSheetWithJoinedTermFirst()
    {
        using var h = new SearchHarness();
        await h.AddDocument("HSK tổng hợp", P,
            ("Sheet: HSK1 danh sách từ vựng", [1, 0, 0]),
            ("Sheet: HSK3 danh sách từ vựng", [0, 1, 0]));
        var search = h.Hybrid(new FakeEmbedder(_ => [0f, 0f, 1f])); // không có kết quả ngữ nghĩa: chỉ xét từ khoá

        var hits = await search.SearchAsync("hsk 3", P, SearchFilter.None, 5, default);

        Assert.Contains("HSK3", hits[0].Text);
    }
}
