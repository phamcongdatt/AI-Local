using System.Text;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;

namespace CleanArch.UnitTests.Search;

public class FindRelatedByFileTests
{
    private static readonly string[] Staff = ["role:all-staff"];

    private sealed class FakeExtractor(string text, bool fail = false) : IContentExtractor
    {
        public bool CanHandle(string mimeType) => true;

        public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default) =>
            Task.FromResult(fail
                ? Result<ExtractedContent>.Failure("File hỏng.")
                : Result<ExtractedContent>.Success(new ExtractedContent([new ExtractedPage(1, text)])));
    }

    private static FindRelatedByFileQueryHandler Handler(SearchHarness h, string text, bool fail = false) =>
        new([new FakeExtractor(text, fail)], h.Hybrid(), h.Audit());

    private static FindRelatedByFileQuery Query(string name, string[] principals, int size = 10) =>
        new(name, new MemoryStream(Encoding.UTF8.GetBytes(new string('a', size))), null, principals, UserKey: "an");

    private const string Content = "hợp đồng bảo hành thiết bị bảo hành thiết bị hợp đồng";

    [Fact]
    public async Task ReturnsRelatedDocuments_OnlyThoseCallerMayRead_OnePerDocument()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Bảo hành chung", Staff, ("điều khoản bảo hành thiết bị", [1, 0, 0]), ("hợp đồng bảo hành", [1, 0, 0]));
        await h.AddDocument("Bảo hành mật", ["role:giam-doc"], ("bảo hành thiết bị hợp đồng mật", [1, 0, 0]));

        var r = await Handler(h, Content).Handle(Query("hd.txt", Staff), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(["Bảo hành chung"], r.Value!.Items.Select(i => i.DocumentTitle));
        Assert.NotEmpty(r.Value.Keywords);
    }

    [Fact]
    public async Task ExcelFile_IsAccepted()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Bảo hành chung", Staff, ("điều khoản bảo hành thiết bị", [1, 0, 0]));

        var r = await Handler(h, Content).Handle(Query("bang.xlsx", Staff), default);

        Assert.True(r.IsSuccess);
        Assert.Equal(["Bảo hành chung"], r.Value!.Items.Select(i => i.DocumentTitle));
    }

    [Fact]
    public async Task NoPrincipals_ReturnsNothing()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Bảo hành chung", Staff, ("điều khoản bảo hành thiết bị", [1, 0, 0]));

        var r = await Handler(h, Content).Handle(Query("hd.txt", []), default);

        Assert.Empty(r.Value!.Items);
    }

    [Theory]
    [InlineData("anh.png")]
    [InlineData("file.exe")]
    [InlineData("khong-co-duoi")]
    public async Task UnsupportedType_IsRejected(string name)
    {
        using var h = new SearchHarness();
        var r = await Handler(h, Content).Handle(Query(name, Staff), default);
        Assert.Equal(FindRelatedByFileQueryHandler.UnsupportedType, r.Error);
    }

    [Fact]
    public async Task TooLarge_IsRejected()
    {
        using var h = new SearchHarness();
        var q = new FindRelatedByFileQuery("a.txt", new MemoryStream(new byte[FindRelatedByFileQueryHandler.MaxFileBytes + 1]), null, Staff);
        Assert.Equal(FindRelatedByFileQueryHandler.TooLarge, (await Handler(h, Content).Handle(q, default)).Error);
    }

    [Fact]
    public async Task EmptyText_AndBrokenFile_AreRejected()
    {
        using var h = new SearchHarness();
        Assert.Equal(FindRelatedByFileQueryHandler.NoText, (await Handler(h, "  ").Handle(Query("a.txt", Staff), default)).Error);
        Assert.Equal("File hỏng.", (await Handler(h, "x", fail: true).Handle(Query("a.pdf", Staff), default)).Error);
    }
}
