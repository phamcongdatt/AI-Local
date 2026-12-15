namespace CleanArch.Application.UseCases.Tenants.DTOs;

public record TenantDto(long Id, string Code, string Name, bool IsActive);
