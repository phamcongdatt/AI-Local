using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Một phiên trò chuyện của một người dùng. Chỉ chủ phiên (UserKey) mới xem được.</summary>
public class ChatSession : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    public required string UserKey { get; set; }
    public required string Title { get; set; }

    /// <summary>Lần có tin nhắn gần nhất; dùng để sắp xếp danh sách phiên.</summary>
    public DateTime LastActivityAt { get; set; }

    public List<ChatMessage> Messages { get; set; } = [];
}
