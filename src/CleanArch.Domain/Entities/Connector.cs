using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

/// <summary>Nguồn nạp tài liệu. ConfigJson không được chứa mật khẩu rõ.</summary>
public class Connector : BaseEntity, ITenantScoped
{
    public long TenantId { get; set; }

    /// <summary>Id của connector "Manual" được seed sẵn trong migration.</summary>
    public const long ManualId = 1;

    public required string Name { get; set; }
    public ConnectorType Type { get; set; }
    public string? ConfigJson { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastSyncAt { get; set; }
}
