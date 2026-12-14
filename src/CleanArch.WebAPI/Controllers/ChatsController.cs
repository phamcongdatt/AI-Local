using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Chats;
using CleanArch.WebAPI.Models.Requests.Chats;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Mỗi người chỉ thao tác được trên phiên của chính mình; danh tính lấy từ IPrincipalResolver, không từ client tự khai.</remarks>
[ApiController]
[Route("api/chats")]
[Authorize(AuthenticationSchemes = AuthSchemes.Any)]
public class ChatsController(ISender sender, IPrincipalResolver principals) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Respond(await sender.Send(new ListChatSessionsQuery((await principals.ResolveAsync(ct)).UserKey), ct));

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct) =>
        Respond(await sender.Send(new GetChatSessionQuery((await principals.ResolveAsync(ct)).UserKey, id), ct));

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Rename(long id, [FromBody] RenameChatRequest req, CancellationToken ct) =>
        Respond(await sender.Send(new RenameChatSessionCommand((await principals.ResolveAsync(ct)).UserKey, id, req.Title), ct));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct) =>
        Respond(await sender.Send(new DeleteChatSessionCommand((await principals.ResolveAsync(ct)).UserKey, id), ct));

    private IActionResult Respond<T>(Result<T> r) =>
        r.IsSuccess ? Ok(r.Value)
        : r.Error == ChatErrors.NotFound ? NotFound(new { error = r.Error })
        : BadRequest(new { error = r.Error });
}
