using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Connectors.DTOs;

/// <param name="ConfigJson">Cấu hình của connector kiểu kéo (watch folder); luôn null với Rest để không lộ hash API key.</param>
/// <param name="WebhookUrl">Chỉ có với connector Rest.</param>
/// <param name="HasApiKey">Chỉ có ý nghĩa với connector Rest: đã được cấp API key hay chưa.</param>
public record ConnectorDto(
    long Id, string Name, ConnectorType Type, bool IsEnabled, DateTime? LastSyncAt,
    string? ConfigJson, string? WebhookUrl, bool HasApiKey);

/// <param name="ApiKey">API key rõ, chỉ trả đúng một lần lúc tạo (connector Rest); null với loại khác.</param>
public record CreatedConnectorDto(long Id, string? ApiKey);
