using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class ConnectorSyncOptions
{
    public const string SectionName = "ConnectorSync";

    /// <summary>Tắt thì worker không tự quét các connector (vẫn chạy tay được qua command).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Chu kỳ quét các connector (giây).</summary>
    [Range(5, 86400)]
    public int IntervalSeconds { get; set; } = 30;
}
