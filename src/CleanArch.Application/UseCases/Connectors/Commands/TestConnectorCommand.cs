using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>Thử kết nối (FR-CON-008). Chỉ kiểm tra, không nạp gì và không đổi dữ liệu.</summary>
public record TestConnectorCommand(long ConnectorId) : IRequest<Result<string>>;

public class TestConnectorCommandHandler(IRepository<Connector> connectors, IEnumerable<IConnector> implementations)
    : IRequestHandler<TestConnectorCommand, Result<string>>
{
    public async Task<Result<string>> Handle(TestConnectorCommand request, CancellationToken ct)
    {
        var connector = await connectors.FirstOrDefaultAsync(c => c.Id == request.ConnectorId,
            c => new { c.Id, c.Type, c.ConfigJson }, ct);
        if (connector is null) return Result<string>.Failure(SetConnectorEnabledCommandHandler.NotFound);

        if (connector.Type == ConnectorType.Rest)
            return string.IsNullOrWhiteSpace(RestConnectorConfig.TryParse(connector.ConfigJson)?.ApiKeyHash)
                ? Result<string>.Failure("Connector chưa có API key.")
                : Result<string>.Success("Connector Rest đã có API key.");

        var implementation = implementations.FirstOrDefault(i => i.Type == connector.Type);
        return implementation is null
            ? Result<string>.Failure($"Loại connector {connector.Type} chưa được hỗ trợ.")
            : await implementation.TestAsync(new ConnectorContext(connector.Id, connector.ConfigJson), ct);
    }
}
