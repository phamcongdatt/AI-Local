using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Extraction;
using CleanArch.Infrastructure.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CleanArch.UnitTests.Extraction;

public class TextChunkerTests
{
    // 100 token mục tiêu, 1 token/từ → 100 từ mỗi chunk, chồng 10 từ.
    private static TextChunker Create(int target = 100, int overlap = 10) =>
        new(MsOptions.Create(new ChunkingOptions { TargetTokens = target, OverlapPercent = overlap, TokensPerWord = 1.0 }));

    private static string Words(int count, string prefix = "w") =>
        string.Join(' ', Enumerable.Range(1, count).Select(i => $"{prefix}{i}"));

    private static int WordCount(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    [Fact]
    public void ShortPage_IsOneChunk_WithPageNumber()
    {
        var chunks = Create().Chunk([new ExtractedPage(3, "Xin chào các bạn.")]);

        var c = Assert.Single(chunks);
        Assert.Equal(0, c.Ordinal);
        Assert.Equal(3, c.PageNumber);
        Assert.Equal("Xin chào các bạn.", c.Text);
    }

    [Fact]
    public void LongPage_IsSplit_EachChunkWithinTargetPlusOverlap_AndOrdinalsAreSequential()
    {
        var text = string.Join("\n\n", Enumerable.Range(0, 12).Select(i => Words(30, $"p{i}_")));
        var chunks = Create().Chunk([new ExtractedPage(1, text)]);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.InRange(WordCount(c.Text), 1, 100));
        Assert.Equal(Enumerable.Range(0, chunks.Count), chunks.Select(c => c.Ordinal));
    }

    [Fact]
    public void ConsecutiveChunks_OverlapByTailWords()
    {
        var text = string.Join("\n\n", Enumerable.Range(0, 8).Select(i => Words(40, $"p{i}_")));
        var chunks = Create().Chunk([new ExtractedPage(1, text)]);

        var prevTail = chunks[0].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[^10..];
        var nextHead = chunks[1].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[..10];
        Assert.Equal(prevTail, nextHead);
    }

    [Fact]
    public void Chunks_NeverCrossPageBoundaries()
    {
        var chunks = Create().Chunk([
            new ExtractedPage(1, Words(150, "a")),
            new ExtractedPage(2, Words(150, "b"))]);

        Assert.All(chunks.Where(c => c.PageNumber == 1),
            c => Assert.All(c.Text.Split(' '), w => Assert.StartsWith("a", w)));
        Assert.All(chunks.Where(c => c.PageNumber == 2),
            c => Assert.All(c.Text.Split(' '), w => Assert.StartsWith("b", w)));
        Assert.Contains(chunks, c => c.PageNumber == 1);
        Assert.Contains(chunks, c => c.PageNumber == 2);
    }

    [Fact]
    public void LongSentenceWithoutPunctuation_IsHardSplitByWords()
    {
        var chunks = Create().Chunk([new ExtractedPage(null, Words(450))]);

        Assert.True(chunks.Count >= 4);
        Assert.All(chunks, c => Assert.True(WordCount(c.Text) <= 110));
        Assert.All(chunks, c => Assert.Null(c.PageNumber));
    }

    [Fact]
    public void NewSection_StartsNewChunk_WithoutOverlap()
    {
        var chunks = Create().Chunk([new ExtractedPage(1, $"Điều 1. {Words(50, "a")}\n\nĐiều 2. {Words(20, "b")}")]);

        Assert.Equal(2, chunks.Count);
        Assert.StartsWith("Điều 2.", chunks[1].Text);
    }

    [Fact]
    public void EmptyOrWhitespacePages_AreSkipped_AndOrdinalStaysContinuous()
    {
        var chunks = Create().Chunk([
            new ExtractedPage(1, "Trang một."), new ExtractedPage(2, "   \n "), new ExtractedPage(3, "Trang ba.")]);

        Assert.Equal([1, 3], chunks.Select(c => c.PageNumber!.Value));
        Assert.Equal([0, 1], chunks.Select(c => c.Ordinal));
    }

    [Fact]
    public void VietnameseDiacritics_ArePreserved_AndOcrConfidenceIsCarried()
    {
        var chunks = Create().Chunk([new ExtractedPage(1, "Quy chế nhân sự: nghỉ phép năm 12 ngày.", false, 0.87)]);

        Assert.Contains("Quy chế nhân sự", chunks[0].Text);
        Assert.Equal(0.87, chunks[0].OcrConfidence);
    }
}
