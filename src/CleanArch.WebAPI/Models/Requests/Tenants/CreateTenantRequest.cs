namespace CleanArch.WebAPI.Models.Requests.Tenants;

public class CreateTenantRequest
{
    public required string Code { get; set; }
    public required string Name { get; set; }
}
