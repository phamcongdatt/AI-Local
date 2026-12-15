using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

public class CitedSourcesTests
{
    private static readonly string[] P = ["group:a"];

    [Theory]
    [InlineData("Là 12 ngày [1].", new[] { 1 })]
    [InlineData("Theo [2] và [1, 3], lặp lại [2]", new[] { 1, 2, 3 })]
    [InlineData("Không có trích dẫn", new int[0])]
    [InlineData("Mảng a[0] không phải nguồn [x]", new[] { 0 })]
    public void CitedIndexes_ParsesSingleAndCommaSeparated(string text, int[] expected) =>
        Assert.Equal(expected, RagPrompt.CitedIndexes(text));

    [Fact]
    public void KeepCited_ReturnsOnlyCitedSources_AndNoneWhenNothingCited()
    {
        IReadOnlyList<AskSourceDto> all = [new(1, 1, "A", null, 0, 1), new(2, 2, "B", null, 0, 2)];

        Assert.Empty(RagPrompt.KeepCited("không trích", all));
        Assert.Equal([2], RagPrompt.KeepCited("chỉ nguồn [2]", all).Select(s => s.Index));
        Assert.Empty(RagPrompt.KeepCited("chỉ [9] không tồn tại", all));
    }

    [Fact]
    public async Task Ask_ReturnsOnlyCitedSources()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế A", P, ("thanh toán công tác phí trong 5 ngày", [1, 0, 0]));
        await h.AddDocument("Quy chế B", P, ("thanh toán công tác phí qua chuyển khoản", [1, 0, 0]));

        var r = await new AskQueryHandler(h.Hybrid(), new FakeChatModel("Trong 5 ngày [2]."), h.Audit())
            .Handle(new AskQuery("thanh toán công tác phí", P), default);

        Assert.Equal([2], r.Value!.Sources.Select(s => s.Index));
    }

    [Fact]
    public void KeepCited_StrongEvidenceWithoutMarkers_KeepsAllSources()
    {
        IReadOnlyList<AskSourceDto> all = [new(1, 1, "A", null, 0, 1), new(2, 2, "B", null, 0, 2)];

        Assert.Equal([1, 2], RagPrompt.KeepCited("quên ghi nguồn", all, strongEvidence: true).Select(s => s.Index));
        Assert.Equal([2], RagPrompt.KeepCited("có nguồn [2]", all, strongEvidence: true).Select(s => s.Index));
        Assert.Empty(RagPrompt.KeepCited("quên ghi nguồn", all, strongEvidence: false));
        Assert.Equal([1, 2], RagPrompt.ResolveCited("không [n]", 2, strongEvidence: true));
        Assert.Empty(RagPrompt.ResolveCited("không [n]", 2, strongEvidence: false));
    }

    [Fact]
    public async Task Stream_StrongEvidenceButNoMarkers_StillReportsSources()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("thanh toán công tác phí", [1, 0, 0]));
        var events = new List<AskStreamEvent>();

        await foreach (var e in new AskStreamQueryHandler(h.Hybrid(), new FakeChatModel("Trong 5 ngày"), h.Audit())
                           .Handle(new AskStreamQuery("thanh toán công tác phí", P), default))
            events.Add(e);

        Assert.Equal([1], events.Single(e => e.Type == "cited").Cited);
    }

    [Fact]
    public async Task Ask_SourcesCarryChunkSnippet()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Bảng lương", P, ("lương tháng 10 phòng IT là 20 triệu", [1, 0, 0]));

        var r = await new AskQueryHandler(h.Hybrid(), new FakeChatModel("Là 20 triệu [1]."), h.Audit())
            .Handle(new AskQuery("lương tháng 10 phòng IT", P), default);

        Assert.Contains("20 triệu", Assert.Single(r.Value!.Sources).Snippet);
    }

    [Fact]
    public async Task Stream_ReportsCitedIndexes_BeforeDone()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("thanh toán công tác phí", [1, 0, 0]));
        var events = new List<AskStreamEvent>();

        await foreach (var e in new AskStreamQueryHandler(h.Hybrid(), new FakeChatModel("Trong 5 ngày [1]"), h.Audit())
                           .Handle(new AskStreamQuery("thanh toán công tác phí", P), default))
            events.Add(e);

        Assert.Equal(["sources", "token", "token", "token", "token", "cited", "done"], events.Select(e => e.Type));
        Assert.Equal([1], events.Single(e => e.Type == "cited").Cited);
    }
}
