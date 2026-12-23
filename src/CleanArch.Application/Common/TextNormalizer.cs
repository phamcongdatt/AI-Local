using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanArch.Application.Common;

/// <summary>Chuẩn hoá văn bản tiếng Việt cho tìm từ khoá: chữ thường, bỏ dấu, tách từ.</summary>
public static partial class TextNormalizer
{
    /// <summary>Từ ngắn hơn ngưỡng này (là, về, gì...) bị bỏ vì khớp gần như mọi đoạn.</summary>
    public const int MinTermLength = 3;

    /// <summary>Ngoại lệ: từ 2 ký tự là số ("10") hoặc viết tắt in hoa ("IT", "HR") vẫn giữ vì mang nghĩa quyết định.</summary>
    private const int ShortTermLength = 2;
    public const int MaxTerms = 12;

    public static string RemoveDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch { 'đ' => 'd', 'Đ' => 'D', _ => ch });
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Tách thành các từ chữ thường (giữ dấu, NFC), bỏ từ quá ngắn (trừ số và viết tắt in hoa 2 ký tự) và trùng, tối đa <see cref="MaxTerms"/>.</summary>
    public static IReadOnlyList<string> Tokenize(string text)
    {
        var terms = new List<string>();
        var current = new StringBuilder();

        foreach (var ch in text.Normalize(NormalizationForm.FormC).Append(' '))
        {
            if (char.IsLetterOrDigit(ch)) { current.Append(ch); continue; }
            var raw = current.ToString();
            current.Clear();
            if (!IsMeaningful(raw)) continue;
            var term = raw.ToLowerInvariant();
            if (!terms.Contains(term)) terms.Add(term);
        }
        return terms.Take(MaxTerms).ToList();
    }

    /// <summary>
    /// Từ hỏi chung chung (không dấu): "cho tôi thông tin về tài liệu..." không nói gì về chủ đề nhưng khớp gần như mọi đoạn,
    /// làm lấn át từ khoá thật. Chỉ dùng khi tìm từ khoá.
    /// </summary>
    private static readonly HashSet<string> GenericTerms = new(StringComparer.Ordinal)
    {
        "cho", "toi", "thong", "tin", "tai", "lieu", "van", "ban", "noi", "dung", "cua", "cac", "nhung", "nhu", "the", "nao",
        "bao", "nhieu", "hay", "can", "muon", "biet", "xem", "tim", "giup", "khong", "duoc", "voi", "trong", "khi", "neu",
        "nay", "anh", "chi", "em", "oi", "gi", "hoi"
    };

    /// <summary>Từ đệm, so cả dấu để không bỏ nhầm "thi" (đua) hay "sao" (chép).</summary>
    private static readonly HashSet<string> FillerWords = new(StringComparer.Ordinal) { "thì", "sao", "vậy" };

    /// <summary>Bỏ từ hỏi chung chung; nếu câu chỉ toàn từ chung thì giữ nguyên để vẫn tìm được gì đó.</summary>
    public static IReadOnlyList<string> WithoutGenericTerms(IReadOnlyList<string> terms)
    {
        var specific = terms.Where(t => !FillerWords.Contains(t)
            && !GenericTerms.Contains(RemoveDiacritics(t).ToLowerInvariant())).ToList();
        return specific.Count > 0 ? specific : terms;
    }

    /// <summary>
    /// Chữ đứng trước một chữ số lẻ ("hsk 3", "điều 5") được ghép liền ("hsk3", "điều5") vì tài liệu thường viết liền;
    /// số lẻ một ký tự bị <see cref="Tokenize"/> bỏ nên nếu không ghép thì mất ý nghĩa quyết định của câu hỏi.
    /// </summary>
    public static IReadOnlyList<string> JoinSingleDigits(string text) =>
        SingleDigitAfterWord().Matches(text.Normalize(NormalizationForm.FormC))
            .Select(m => (m.Groups[1].Value + m.Groups[2].Value).ToLowerInvariant())
            .Distinct().ToList();

    [GeneratedRegex(@"(?<![\p{L}\d])(\p{L}{2,})\s+(\d)(?![\p{L}\d])")]
    private static partial Regex SingleDigitAfterWord();

    /// <summary>
    /// Từ có xuất hiện nguyên vẹn trong văn bản không ("ai" không khớp trong "hai"). Chữ và số tính là hai phần riêng
    /// nên "hsk" vẫn khớp "hsk1". Chữ Hán viết liền nên giữ cách khớp chuỗi con.
    /// </summary>
    public static bool ContainsWord(string text, string term)
    {
        if (term.Length == 0) return false;
        if (term.Any(IsCjk)) return text.Contains(term, StringComparison.Ordinal);

        for (var i = text.IndexOf(term, StringComparison.Ordinal); i >= 0;
             i = text.IndexOf(term, i + 1, StringComparison.Ordinal))
        {
            var end = i + term.Length;
            if ((i == 0 || !SameWord(text[i - 1], term[0])) && (end == text.Length || !SameWord(term[^1], text[end])))
                return true;
        }
        return false;
    }

    private static bool IsCjk(char c) => c is >= '\u3400' and <= '\u9FFF';

    private static bool SameWord(char a, char b) =>
        (char.IsLetter(a) && char.IsLetter(b) && !IsCjk(a) && !IsCjk(b)) || (char.IsDigit(a) && char.IsDigit(b));

    private static bool IsMeaningful(string raw) =>
        raw.Length >= MinTermLength
        || (raw.Length == ShortTermLength && (raw.All(char.IsDigit) || raw.All(char.IsUpper)));
}
