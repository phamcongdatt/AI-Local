using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Hàng đợi nạp tài liệu; worker nền xử lý theo State.</summary>
public class IngestJob : BaseEntity
{
    public long DocumentId { get; set; }
    public Document? Document { get; set; }
    public IngestJobState State { get; set; } = IngestJobState.Pending;
    public int Attempts { get; set; }

    /// <summary>Lỗi đã làm sạch, không chứa nội dung tài liệu.</summary>
    public string? Error { get; set; }

    /// <summary>Không xử lý trước thời điểm này (backoff khi thử lại).</summary>
    public DateTime? NextAttemptAt { get; set; }

    /// <summary>Thời điểm bắt đầu xử lý; dùng phát hiện job kẹt.</summary>
    public DateTime? StartedAt { get; set; }
}
