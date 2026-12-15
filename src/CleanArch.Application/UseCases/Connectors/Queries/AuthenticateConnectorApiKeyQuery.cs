using System.Security.Cryptography;
using System.Text;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Queries;

/// <summary>
/// Kiểm tra API key của một connector Rest. Mọi lỗi trả cùng một thông báo, không lộ connector nào tồn tại.
/// Thành công thì phần còn lại của request làm việc trong tenant của connector (cổng này không có JWT nên tenant do connector quyết định).
/// </summary>
public record AuthenticateConnectorApiKeyQuery(long ConnectorId, string? ApiKey) : IRequest<Result<long>>;

public class AuthenticateConnectorApiKeyQueryHandler(IRepository<Connector> connectors, ITenantContext? tenant = null)
    : IRequestHandler<AuthenticateConnectorApiKeyQuery, Result<long>>
{
    private const string Invalid = "API key không hợp lệ.";

    public async Task<Result<long>> Handle(AuthenticateConnectorApiKeyQuery request, CancellationToken ct)
    {
        // Chưa biết tenant nên tra cứu connector ở chế độ hệ thống; sau đó mới thu hẹp vào tenant của nó.
        using var lookup = tenant?.EnterSystem();
        var connector = await connectors.FirstOrDefaultAsync(
            c => c.Id == request.ConnectorId && c.IsEnabled && c.Type == ConnectorType.Rest,
            c => new { c.Id, c.ConfigJson, c.TenantId }, ct);
        var expected = RestConnectorConfig.TryParse(connector?.ConfigJson)?.ApiKeyHash;

        if (connector is null || string.IsNullOrWhiteSpace(expected) || string.IsNullOrEmpty(request.ApiKey))
            return Result<long>.Failure(Invalid);

        var actual = RestConnectorConfig.HashApiKey(request.ApiKey);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(expected.Trim().ToLowerInvariant())))
            return Result<long>.Failure(Invalid);

        lookup?.Dispose();
        tenant?.Enter(connector.TenantId);
        return Result<long>.Success(connector.Id);
    }
}
