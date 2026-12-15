using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.WebAPI.Models.Requests.Acl;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <summary>Cây phân quyền (con thuộc cha) của tenant hiện hành do quản trị viên cấu hình.</summary>
[ApiController]
[Route("api/acl/principal-edges")]
[Authorize(Policy = AuthPolicies.Admin)]
public class PrincipalEdgesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok((await sender.Send(new ListPrincipalEdgesQuery(), ct)).Value);

    [HttpPut]
    public async Task<IActionResult> Replace([FromBody] ReplacePrincipalEdgesRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new ReplacePrincipalEdgesCommand(req.Edges.Select(e => new PrincipalEdgeDto(e.Child, e.Parent)).ToList()), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }
}
