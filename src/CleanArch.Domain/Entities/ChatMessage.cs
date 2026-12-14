using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

public class ChatMessage : BaseEntity
{
    public long SessionId { get; set; }
    public ChatSession? Session { get; set; }
    public ChatRole Role { get; set; }
    public required string Content { get; set; }

    /// <summary>JSON các nguồn được trích dẫn (tên tài liệu, trang, đoạn trích ngắn), chỉ có ở câu trả lời dựa trên tài liệu.</summary>
    public string? SourcesJson { get; set; }

    /// <summary>true khi là câu trả lời xã giao, không dựa trên tài liệu.</summary>
    public bool IsChat { get; set; }
}
