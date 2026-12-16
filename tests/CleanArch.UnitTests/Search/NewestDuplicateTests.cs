using CleanArch.Application.Interfaces;

namespace CleanArch.UnitTests.Search;

public class NewestDuplicateTests
{
    private static readonly string[] Staff = ["role:all-staff"];
    private const string Text = "Nhân viên được nghỉ phép năm mười hai ngày mỗi năm theo quy chế.";

    [Fact]
    public async Task SameContentInTwoDocuments_OnlyTheNewerOneIsReturned()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế cũ", Staff, (Text, [1, 0, 0]));
        await h.AddDocument("Quy chế mới", Staff, (Text.ToUpperInvariant(), [1, 0, 0]));

        var hits = await h.Hybrid().SearchAsync("nghỉ phép năm", Staff, SearchFilter.None, 10, default);

        Assert.Equal(["Quy chế mới"], hits.Select(x => x.DocumentTitle));
    }

    [Fact]
    public async Task DifferentContent_IsNotMerged()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế A", Staff, (Text, [1, 0, 0]));
        await h.AddDocument("Quy chế B", Staff, ("Nhân viên nghỉ phép năm được cộng thêm một ngày cho mỗi năm thâm niên.", [1, 0, 0]));

        var hits = await h.Hybrid().SearchAsync("nghỉ phép năm", Staff, SearchFilter.None, 10, default);

        Assert.Equal(2, hits.Select(x => x.DocumentTitle).Distinct().Count());
    }
}
