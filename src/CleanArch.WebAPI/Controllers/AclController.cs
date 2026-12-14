using CleanArch.Application.UseCases.Acl;
using CleanArch.WebAPI.Models.Requests.Acl;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <summary>Ánh xạ user → principal do quản trị viên cấu hình tay (FR-ACL-005a).</summary>
[ApiController]
[Route("api/acl/user-principals")]
[Authorize(Policy = AuthPolicies.Admin)]
public class AclController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? userKey, CancellationToken ct)
    {
        var r = await sender.Send(new GetUserPrincipalsQuery(userKey), ct);
        return Ok(r.Value);
    }

    [HttpPut("{userKey}")]
    public async Task<IActionResult> Replace(string userKey, [FromBody] ReplaceUserPrincipalsRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new ReplaceUserPrincipalsCommand(userKey, req.Principals), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }
}
