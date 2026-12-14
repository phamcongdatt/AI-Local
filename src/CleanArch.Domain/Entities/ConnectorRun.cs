using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Nhật ký một lần chạy đồng bộ của connector (FR-CON-008).</summary>
public class ConnectorRun : BaseEntity
{
    public long ConnectorId { get; set; }
    public Connector? Connector { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime FinishedAt { get; set; }
    public int Scanned { get; set; }
    public int Ingested { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }

    /// <summary>Lỗi mức connector (cấu hình sai, không truy cập được nguồn); null nếu chạy được.</summary>
    public string? Error { get; set; }
}
