using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Tenants;

/// <summary>Khoá/mở tenant. Tenant bị khoá không còn xác định được người gọi nên mọi truy cập đều bị từ chối.</summary>
public record SetTenantActiveCommand(long TenantId, bool IsActive) : IRequest<Result<bool>>;

public class SetTenantActiveCommandHandler(IRepository<Tenant> tenants, IUnitOfWork uow) : IRequestHandler<SetTenantActiveCommand, Result<bool>>
{
    public const string NotFound = "Không tìm thấy tenant.";

    public async Task<Result<bool>> Handle(SetTenantActiveCommand request, CancellationToken ct)
    {
        if (request.TenantId == Tenant.DefaultId && !request.IsActive)
            return Result<bool>.Failure("Không được khoá tenant mặc định.");

        var tenant = await tenants.GetByIdAsync(request.TenantId, ct);
        if (tenant is null) return Result<bool>.Failure(NotFound);

        tenant.IsActive = request.IsActive;
        tenants.Update(tenant);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(tenant.IsActive);
    }
}
