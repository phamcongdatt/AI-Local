namespace CleanArch.Application.UseCases.Documents;

/// <summary>Quy tắc thử lại và phục hồi cho hàng đợi nạp tài liệu.</summary>
public static class IngestPolicy
{
    public const int MaxAttempts = 3;

    /// <summary>Job ở trạng thái Processing quá lâu (worker chết giữa chừng) bị coi là kẹt.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    public const int MaxErrorLength = 2000;

    /// <summary>Đoạn OCR có độ tin cậy dưới ngưỡng này được coi là kém, cần người kiểm tra/quét lại.</summary>
    public const double LowOcrConfidence = 0.6;

    /// <summary>Chờ lâu dần giữa các lần thử lại: 30s, 120s, ...</summary>
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(30 * attempts * attempts);
}
