using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Connectors.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Queries;

/// <summary>Các lần chạy gần nhất của một connector, mới nhất trước (FR-CON-008).</summary>
public record ListConnectorRunsQuery(long ConnectorId, int Take = 20) : IRequest<Result<IReadOnlyList<ConnectorRunDto>>>;

public class ListConnectorRunsQueryValidator : AbstractValidator<ListConnectorRunsQuery>
{
    public ListConnectorRunsQueryValidator() => RuleFor(x => x.Take).InclusiveBetween(1, 100);
}

public class ListConnectorRunsQueryHandler(IRepository<Connector> connectors, IRepository<ConnectorRun> runs)
    : IRequestHandler<ListConnectorRunsQuery, Result<IReadOnlyList<ConnectorRunDto>>>
{
    public async Task<Result<IReadOnlyList<ConnectorRunDto>>> Handle(ListConnectorRunsQuery request, CancellationToken ct)
    {
        if (!await connectors.AnyAsync(c => c.Id == request.ConnectorId, ct))
            return Result<IReadOnlyList<ConnectorRunDto>>.Failure(SetConnectorEnabledCommandHandler.NotFound);

        var rows = await runs.ListAsync(r => r.ConnectorId == request.ConnectorId,
            r => new ConnectorRunDto(r.Id, r.StartedAt, r.FinishedAt, r.Scanned, r.Ingested, r.Skipped, r.Failed, r.Error),
            r => r.StartedAt, 0, request.Take, ct, descending: true);
        return Result<IReadOnlyList<ConnectorRunDto>>.Success(rows);
    }
}
