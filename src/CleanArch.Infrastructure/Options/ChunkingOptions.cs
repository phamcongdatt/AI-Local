using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class ChunkingOptions
{
    public const string SectionName = "Chunking";

    /// <summary>Kích thước đoạn mục tiêu, tính theo token ước lượng.</summary>
    [Range(50, 4000)]
    public int TargetTokens { get; set; } = 500;

    /// <summary>Phần trăm chồng lặp giữa hai đoạn liên tiếp.</summary>
    [Range(0, 50)]
    public int OverlapPercent { get; set; } = 12;

    /// <summary>Số token ước lượng trên mỗi từ (âm tiết) tiếng Việt; không có tokenizer .NET của bge-m3 nên ước lượng.</summary>
    [Range(1.0, 3.0)]
    public double TokensPerWord { get; set; } = 1.3;
}
