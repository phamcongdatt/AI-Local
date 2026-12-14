using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Connectors.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Queries;

public record ListConnectorsQuery : IRequest<Result<IReadOnlyList<ConnectorDto>>>;

public class ListConnectorsQueryHandler(IRepository<Connector> connectors)
    : IRequestHandler<ListConnectorsQuery, Result<IReadOnlyList<ConnectorDto>>>
{
    private const int MaxConnectors = 1000;

    public async Task<Result<IReadOnlyList<ConnectorDto>>> Handle(ListConnectorsQuery request, CancellationToken ct)
    {
        var rows = await connectors.ListAsync(null,
            c => new { c.Id, c.Name, c.Type, c.IsEnabled, c.LastSyncAt, c.ConfigJson },
            c => c.Id, 0, MaxConnectors, ct);

        var dtos = rows.Select(c =>
        {
            if (c.Type != ConnectorType.Rest)
                return new ConnectorDto(c.Id, c.Name, c.Type, c.IsEnabled, c.LastSyncAt, c.ConfigJson, null, false);

            var rest = RestConnectorConfig.TryParse(c.ConfigJson);
            return new ConnectorDto(c.Id, c.Name, c.Type, c.IsEnabled, c.LastSyncAt, null,
                rest?.WebhookUrl, !string.IsNullOrWhiteSpace(rest?.ApiKeyHash));
        }).ToList();

        return Result<IReadOnlyList<ConnectorDto>>.Success(dtos);
    }
}
