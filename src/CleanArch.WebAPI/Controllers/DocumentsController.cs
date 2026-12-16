using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Domain.Entities;
using CleanArch.WebAPI.Models.Requests.Documents;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>
/// Upload và xem trạng thái dành cho quản trị (JWT role admin). Mở file gốc theo ACL của người gọi.
/// Upload bằng API key của hệ thống ngoài, webhook sẽ làm ở KV-042.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class DocumentsController(ISender sender, IPrincipalResolver principals, AuditRecorder audit) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> List([FromQuery] DocumentStatus? status, [FromQuery] long? connectorId,
        [FromQuery] string? title, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var r = await sender.Send(new ListDocumentsQuery(status, connectorId, title, page, pageSize), ct);
        return Ok(r.Value);
    }

    /// <summary>Cây tài liệu theo phòng ban, đã lọc theo quyền của người gọi (admin thấy tất cả).</summary>
    [HttpGet("tree")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Any)]
    public async Task<IActionResult> Tree(CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var r = await sender.Send(new GetDocumentTreeQuery(caller.Principals, caller.IsAdmin), ct);
        return Ok(r.Value);
    }

    [HttpGet("{id:long}")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentByIdQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : NotFound(new { error = r.Error });
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.Admin)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload([FromForm] UploadDocumentRequest req, CancellationToken ct)
    {
        await using var stream = req.File.OpenReadStream();
        var r = await sender.Send(new UploadDocumentCommand(req.File.FileName, stream, req.Title, ExternalId: req.ExternalId, Acl: req.Acl), ct);
        return r.IsSuccess
            ? AcceptedAtAction(nameof(Get), new { id = r.Value!.DocumentId }, r.Value)
            : BadRequest(new { error = r.Error });
    }

    /// <summary>Xoá mềm tài liệu (FR-ING-006).</summary>
    [HttpDelete("{id:long}")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct) =>
        await Audited(await sender.Send(new DeleteDocumentCommand(id), ct), AuditActions.DocumentDelete, id, ct);

    /// <summary>Xử lý lại tài liệu đang ở trạng thái Lỗi.</summary>
    [HttpPost("{id:long}/reprocess")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Reprocess(long id, CancellationToken ct) =>
        await Audited(await sender.Send(new ReprocessDocumentCommand(id), ct), AuditActions.DocumentReprocess, id, ct);

    private async Task<IActionResult> Audited(CleanArch.Application.Common.Result<bool> result, string action, long documentId, CancellationToken ct)
    {
        if (!result.IsSuccess)
            return result.Error == DeleteDocumentCommandHandler.NotFound
                ? NotFound(new { error = result.Error })
                : BadRequest(new { error = result.Error });

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, action, null, [], [documentId], ct);
        return NoContent();
    }

    /// <summary>Mở file gốc; 403 nếu người gọi không có quyền với tài liệu (FR-ACL-008).</summary>
    [HttpGet("{id:long}/file")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Any)]
    public async Task<IActionResult> File(long id, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var r = await sender.Send(new OpenDocumentFileQuery(id, caller.Principals, caller.UserKey, caller.IsAdmin), ct);

        switch (r.Outcome)
        {
            case DocumentFileOutcome.Forbidden:
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Bạn không có quyền xem tài liệu này." });
            case DocumentFileOutcome.NotFound:
                return NotFound(new { error = "Không tìm thấy tài liệu." });
        }

        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = r.FileName }.ToString();
        return File(r.Content!, r.MimeType!, enableRangeProcessing: true);
    }
}
