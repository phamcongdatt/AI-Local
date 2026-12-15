using CleanArch.Application.UseCases.Tenants;
using CleanArch.WebAPI.Models.Requests.Tenants;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <summary>Quản lý tenant (hệ thống khách dùng chung kho): chỉ superadmin.</summary>
[ApiController]
[Route("api/tenants")]
[Authorize(Policy = AuthPolicies.SuperAdmin)]
public class TenantsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok((await sender.Send(new ListTenantsQuery(), ct)).Value);

    [HttpPost]
    public async Task<IActionResult> Create(CreateTenantRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new CreateTenantCommand(req.Code, req.Name), ct);
        return r.IsSuccess ? StatusCode(StatusCodes.Status201Created, r.Value) : BadRequest(new { error = r.Error });
    }

    [HttpPut("{id:long}/active")]
    public async Task<IActionResult> SetActive(long id, SetTenantActiveRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new SetTenantActiveCommand(id, req.IsActive), ct);
        if (r.IsSuccess) return Ok(new { isActive = r.Value });
        return r.Error == SetTenantActiveCommandHandler.NotFound ? NotFound(new { error = r.Error }) : BadRequest(new { error = r.Error });
    }
}
