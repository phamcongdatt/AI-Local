using System.Text.RegularExpressions;
using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Tenants.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Tenants;

/// <summary>Tạo tenant mới cùng connector Manual riêng của nó (nguồn mặc định cho upload thủ công).</summary>
public record CreateTenantCommand(string Code, string Name) : IRequest<Result<TenantDto>>;

public partial class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$")]
    private static partial Regex ValidCode();

    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Must(c => ValidCode().IsMatch(c.Trim().ToLowerInvariant()))
            .WithMessage("Mã tenant chỉ gồm chữ thường, số và dấu gạch ngang, tối đa 64 ký tự.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

public class CreateTenantCommandHandler(IRepository<Tenant> tenants, IRepository<Connector> connectors, IUnitOfWork uow)
    : IRequestHandler<CreateTenantCommand, Result<TenantDto>>
{
    public async Task<Result<TenantDto>> Handle(CreateTenantCommand request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToLowerInvariant();
        if (await tenants.AnyAsync(t => t.Code == code, ct))
            return Result<TenantDto>.Failure("Mã tenant đã tồn tại.");

        var tenant = new Tenant { Code = code, Name = request.Name.Trim() };
        await uow.ExecuteInTransactionAsync(async token =>
        {
            await tenants.AddAsync(tenant, token);
            await uow.SaveChangesAsync(token);
            // Gán tenant tường minh: tenant của người gọi (superadmin) không phải tenant của connector này.
            await connectors.AddAsync(new Connector { Name = "Manual", Type = ConnectorType.Manual, TenantId = tenant.Id }, token);
            await uow.SaveChangesAsync(token);
        }, ct);

        return Result<TenantDto>.Success(new TenantDto(tenant.Id, tenant.Code, tenant.Name, tenant.IsActive));
    }
}
