using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;
using CleanArch.WebAPI.Models.Requests.Search;
using MediatR;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Danh tính lấy từ JWT hoặc danh tính ký HMAC (IPrincipalResolver); không tin trường client tự khai.</remarks>
[ApiController]
[Route("api/search")]
[Authorize(AuthenticationSchemes = AuthSchemes.Any)]
public class SearchController(ISender sender, IPrincipalResolver principals) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Search([FromBody] SearchRequest req, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var filter = new SearchFilter(req.ConnectorId, req.MimeType, req.From, req.To, caller.IsAdmin);
        var r = await sender.Send(
            new SearchQuery(req.Query, caller.Principals, filter, req.Page, req.PageSize, caller.UserKey), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }
}
