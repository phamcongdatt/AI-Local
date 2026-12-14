using System.Text.RegularExpressions;

namespace CleanArch.Application.UseCases.Ask;

/// <summary>Chuẩn bị lịch sử hội thoại đưa cho model: bỏ chỉ số trích dẫn, cắt gọn. Không bao giờ chứa đoạn trích tài liệu.</summary>
public static partial class ConversationHistory
{
    /// <summary>Số tin nhắn gần nhất của phiên được đưa vào làm ngữ cảnh.</summary>
    public const int MaxMessages = 6;

    private const int MaxMessageLength = 500;

    [GeneratedRegex(@"\s*\[\d+(?:\s*,\s*\d+)*\]")]
    private static partial Regex CitationPattern();

    public static string Clean(string content)
    {
        var text = CitationPattern().Replace(content, "").Trim();
        return text.Length <= MaxMessageLength ? text : text[..MaxMessageLength] + "…";
    }
}
