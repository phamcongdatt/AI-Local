using System.Text.Json;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Chats;
using CleanArch.WebAPI.Models.Requests.Ask;
using MediatR;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Danh tính lấy từ JWT hoặc danh tính ký HMAC (IPrincipalResolver); không tin trường client tự khai.</remarks>
[ApiController]
[Route("api/ask")]
[Authorize(AuthenticationSchemes = AuthSchemes.Any)]
public class AskController(ISender sender, IPrincipalResolver principals) : ControllerBase
{
    private static readonly JsonSerializerOptions SseJson = new(JsonSerializerDefaults.Web);

    [HttpPost]
    public async Task<IActionResult> Ask([FromBody] AskRequest req, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var r = await sender.Send(new AskQuery(req.Question, caller.Principals, ToFilter(req, caller.IsAdmin), caller.UserKey), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }

    /// <summary>SSE: sự kiện <c>sources</c> trước, rồi <c>token</c>, cuối cùng <c>done</c> (hoặc <c>error</c>).</summary>
    [HttpPost("stream")]
    public async Task Stream([FromBody] AskRequest req, CancellationToken ct)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";

        var caller = await principals.ResolveAsync(ct);
        var query = new ChatAskStreamQuery(req.Question, caller.Principals, ToFilter(req, caller.IsAdmin), caller.UserKey, req.SessionId);
        try
        {
            await foreach (var e in sender.CreateStream(query, ct))
            {
                await Response.WriteAsync($"event: {e.Type}\ndata: {JsonSerializer.Serialize(e, SseJson)}\n\n", ct);
                await Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Client ngắt kết nối: dừng sinh token, không phải lỗi.
        }
    }

    private static SearchFilter ToFilter(AskRequest req, bool isAdmin) => new(req.ConnectorId, req.MimeType, AllDocuments: isAdmin);
}
