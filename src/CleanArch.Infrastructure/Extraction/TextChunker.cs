using System.Text;
using System.Text.RegularExpressions;
using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace CleanArch.Infrastructure.Extraction;

/// <summary>
/// Tách theo cấu trúc: đoạn văn → câu → từ (khi đoạn quá dài), gom tới kích thước mục tiêu.
/// Chunk không vượt ranh giới trang để trích dẫn đúng số trang.
/// </summary>
public partial class TextChunker(IOptions<ChunkingOptions> options) : IChunker
{
    /// <summary>Mục ngắn hơn ngưỡng này được gộp với mục sau, tránh đoạn vụn chỉ có tiêu đề.</summary>
    private const int MinSectionWords = 40;

    private readonly int _targetWords = Math.Max(1, (int)(options.Value.TargetTokens / options.Value.TokensPerWord));
    private readonly int _overlapWords = (int)(options.Value.TargetTokens / options.Value.TokensPerWord
                                               * options.Value.OverlapPercent / 100.0);

    public IReadOnlyList<TextChunk> Chunk(IReadOnlyList<ExtractedPage> pages)
    {
        var chunks = new List<TextChunk>();
        foreach (var page in pages)
        {
            if (string.IsNullOrWhiteSpace(page.Text)) continue;
            // NFC: PDF/Word đôi khi trả dấu tiếng Việt dạng tổ hợp, gây lệch khi tìm kiếm.
            foreach (var text in ChunkPage(page.Text.Normalize(NormalizationForm.FormC)))
                chunks.Add(new TextChunk(chunks.Count, page.PageNumber, text, page.OcrConfidence));
        }
        return chunks;
    }

    private IEnumerable<string> ChunkPage(string pageText)
    {
        var current = new List<string>();   // các đoạn (segment) đang gom
        var currentWords = 0;
        string[] carry = [];                // từ chồng lặp từ chunk trước

        foreach (var segment in Segments(pageText))
        {
            var words = CountWords(segment);
            var newSection = currentWords >= MinSectionWords && SectionHeading().IsMatch(segment);
            var full = currentWords > 0 && currentWords + carry.Length + words > _targetWords;
            if (newSection || full)
            {
                var text = Compose(carry, current);
                yield return text;
                // Sang mục mới thì không chồng lặp, để đoạn không lẫn hai chủ đề.
                carry = newSection ? [] : TailWords(text, _overlapWords);
                current.Clear();
                currentWords = 0;
            }
            current.Add(segment);
            currentWords += words;
        }

        if (current.Count > 0)
            yield return Compose(carry, current);
    }

    /// <summary>Chia trang thành các đoạn nhỏ, mỗi đoạn không quá kích thước mục tiêu.</summary>
    private IEnumerable<string> Segments(string pageText)
    {
        foreach (var paragraph in ParagraphSplit().Split(pageText))
        {
            var p = paragraph.Trim();
            if (p.Length == 0) continue;
            if (CountWords(p) <= _targetWords) { yield return p; continue; }

            foreach (var sentence in SentenceSplit().Split(p))
            {
                var s = sentence.Trim();
                if (s.Length == 0) continue;
                if (CountWords(s) <= _targetWords) { yield return s; continue; }

                // Câu dài bất thường (không dấu chấm): cắt cứng theo từ.
                var words = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i < words.Length; i += _targetWords)
                    yield return string.Join(' ', words.Skip(i).Take(_targetWords));
            }
        }
    }

    private static string Compose(string[] carry, List<string> segments)
    {
        var sb = new StringBuilder();
        if (carry.Length > 0) sb.Append(string.Join(' ', carry)).Append(' ');
        sb.Append(string.Join("\n\n", segments));
        return sb.ToString();
    }

    private static string[] TailWords(string text, int count)
    {
        if (count <= 0) return [];
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= count ? [] : words[^count..];
    }

    private static int CountWords(string text)
    {
        var count = 0;
        var inWord = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) inWord = false;
            else if (!inWord) { inWord = true; count++; }
        }
        return count;
    }

    [GeneratedRegex(@"^((Chương|CHƯƠNG|Mục|MỤC|Điều|ĐIỀU|Phần|PHẦN|Phụ lục|PHỤ LỤC|Câu)\s+(\d+|[IVXLC]+)\b|[IVX]+\.\s|Sheet:)")]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"\r?\n\s*\r?\n")]
    private static partial Regex ParagraphSplit();

    [GeneratedRegex(@"(?<=[.!?…])\s+")]
    private static partial Regex SentenceSplit();
}
