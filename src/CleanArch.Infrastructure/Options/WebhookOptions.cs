using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class WebhookOptions
{
    public const string SectionName = "Webhook";

    /// <summary>Mặc định tắt: hệ thống không được gọi ra mạng ngoài trừ khi người vận hành bật rõ ràng (AC-05).</summary>
    public bool Enabled { get; set; }

    [Range(1, 120)]
    public int TimeoutSeconds { get; set; } = 10;
}
