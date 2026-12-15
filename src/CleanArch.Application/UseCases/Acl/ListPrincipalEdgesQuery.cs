using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <summary>Cây phân quyền (các cạnh con → cha) của tenant hiện hành.</summary>
public record ListPrincipalEdgesQuery : IRequest<Result<IReadOnlyList<PrincipalEdgeDto>>>;

public class ListPrincipalEdgesQueryHandler(IRepository<PrincipalEdge> edges)
    : IRequestHandler<ListPrincipalEdgesQuery, Result<IReadOnlyList<PrincipalEdgeDto>>>
{
    public const int MaxRows = 5000;

    public async Task<Result<IReadOnlyList<PrincipalEdgeDto>>> Handle(ListPrincipalEdgesQuery request, CancellationToken ct)
    {
        IReadOnlyList<PrincipalEdgeDto> items = await edges.ListAsync(null,
            e => new PrincipalEdgeDto(e.ChildPrincipal, e.ParentPrincipal), e => e.ChildPrincipal, 0, MaxRows, ct);
        return Result<IReadOnlyList<PrincipalEdgeDto>>.Success(items);
    }
}
