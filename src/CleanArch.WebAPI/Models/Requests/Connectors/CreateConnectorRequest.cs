using CleanArch.Domain.Entities;

namespace CleanArch.WebAPI.Models.Requests.Connectors;

/// <param name="ConfigJson">Cấu hình dạng chuỗi JSON cho connector kiểu kéo (watch folder).</param>
/// <param name="WebhookUrl">Chỉ dùng cho connector Rest.</param>
public record CreateConnectorRequest(string Name, ConnectorType Type, string? ConfigJson = null, string? WebhookUrl = null);

public record SetConnectorEnabledRequest(bool IsEnabled);

public record UpdateConnectorRequest(string Name, string? ConfigJson = null, string? WebhookUrl = null);
