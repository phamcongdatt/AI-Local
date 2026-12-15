using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Tenants.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Tenants;

public record ListTenantsQuery : IRequest<Result<IReadOnlyList<TenantDto>>>;

public class ListTenantsQueryHandler(IRepository<Tenant> tenants) : IRequestHandler<ListTenantsQuery, Result<IReadOnlyList<TenantDto>>>
{
    private const int MaxRows = 1000;

    public async Task<Result<IReadOnlyList<TenantDto>>> Handle(ListTenantsQuery request, CancellationToken ct)
    {
        IReadOnlyList<TenantDto> items = await tenants.ListAsync(null, t => new TenantDto(t.Id, t.Code, t.Name, t.IsActive),
            t => t.Id, 0, MaxRows, ct);
        return Result<IReadOnlyList<TenantDto>>.Success(items);
    }
}
