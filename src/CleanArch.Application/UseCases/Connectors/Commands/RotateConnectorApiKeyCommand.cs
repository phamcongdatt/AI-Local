using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>Cấp API key mới cho connector Rest; key cũ mất hiệu lực ngay. Key rõ chỉ trả một lần.</summary>
public record RotateConnectorApiKeyCommand(long ConnectorId) : IRequest<Result<string>>;

public class RotateConnectorApiKeyCommandHandler(IRepository<Connector> connectors, IUnitOfWork uow)
    : IRequestHandler<RotateConnectorApiKeyCommand, Result<string>>
{
    public async Task<Result<string>> Handle(RotateConnectorApiKeyCommand request, CancellationToken ct)
    {
        var connector = await connectors.GetByIdAsync(request.ConnectorId, ct);
        if (connector is null) return Result<string>.Failure(SetConnectorEnabledCommandHandler.NotFound);
        if (connector.Type != ConnectorType.Rest) return Result<string>.Failure("Chỉ connector Rest dùng API key.");

        var apiKey = RestConnectorConfig.GenerateApiKey();
        var config = RestConnectorConfig.TryParse(connector.ConfigJson) ?? new RestConnectorConfig();
        config.ApiKeyHash = RestConnectorConfig.HashApiKey(apiKey);

        connector.ConfigJson = config.ToJson();
        connectors.Update(connector);
        await uow.SaveChangesAsync(ct);
        return Result<string>.Success(apiKey);
    }
}
