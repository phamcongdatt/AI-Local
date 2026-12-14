using System.Security.Cryptography;
using System.Text;
using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Queries;

/// <summary>Kiểm tra API key của một connector Rest. Mọi lỗi trả cùng một thông báo, không lộ connector nào tồn tại.</summary>
public record AuthenticateConnectorApiKeyQuery(long ConnectorId, string? ApiKey) : IRequest<Result<long>>;

public class AuthenticateConnectorApiKeyQueryHandler(IRepository<Connector> connectors)
    : IRequestHandler<AuthenticateConnectorApiKeyQuery, Result<long>>
{
    private const string Invalid = "API key không hợp lệ.";

    public async Task<Result<long>> Handle(AuthenticateConnectorApiKeyQuery request, CancellationToken ct)
    {
        var connector = await connectors.FirstOrDefaultAsync(
            c => c.Id == request.ConnectorId && c.IsEnabled && c.Type == ConnectorType.Rest,
            c => new { c.Id, c.ConfigJson }, ct);
        var expected = RestConnectorConfig.TryParse(connector?.ConfigJson)?.ApiKeyHash;

        if (connector is null || string.IsNullOrWhiteSpace(expected) || string.IsNullOrEmpty(request.ApiKey))
            return Result<long>.Failure(Invalid);

        var actual = RestConnectorConfig.HashApiKey(request.ApiKey);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(expected.Trim().ToLowerInvariant()))
            ? Result<long>.Success(connector.Id)
            : Result<long>.Failure(Invalid);
    }
}
