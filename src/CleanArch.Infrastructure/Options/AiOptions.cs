using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class AiOptions
{
    public const string SectionName = "Ai";

    [Required, Url]
    public string Endpoint { get; set; } = "http://localhost:11434";

    [Required]
    public string ChatModel { get; set; } = "qwen2.5:3b";

    [Required]
    public string EmbeddingModel { get; set; } = "bge-m3";

    /// <summary>Thời gian chờ tối đa một request tới model (giây); máy yếu cần lớn.</summary>
    [Range(5, 1800)]
    public int TimeoutSeconds { get; set; } = 300;

    /// <summary>Số chiều vector của model embedding (bge-m3 = 1024); vector sai số chiều bị từ chối.</summary>
    [Range(1, 8192)]
    public int EmbeddingDimensions { get; set; } = 1024;

    [Range(1, 256)]
    public int EmbeddingBatchSize { get; set; } = 16;

    /// <summary>Số lô embedding chạy song song; máy yếu nên để 1.</summary>
    [Range(1, 8)]
    public int EmbeddingMaxParallel { get; set; } = 1;

    [Range(1, 10)]
    public int EmbeddingMaxAttempts { get; set; } = 3;

    /// <summary>Thời gian chờ cơ sở (ms) giữa các lần thử lại; nhân đôi sau mỗi lần.</summary>
    [Range(0, 60000)]
    public int EmbeddingRetryDelayMs { get; set; } = 1000;
}
