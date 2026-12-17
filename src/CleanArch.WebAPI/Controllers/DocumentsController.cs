using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Application.UseCases.Folders;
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
        var r = await sender.Send(new UploadDocumentCommand(req.File.FileName, stream, req.Title, ExternalId: req.ExternalId, Acl: req.Acl, Path: req.Path), ct);
        if (!r.IsSuccess) return BadRequest(new { error = r.Error });

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordUploadAsync(caller.UserKey, req.File.FileName, req.ExternalId, r.Value!, ct);
        return AcceptedAtAction(nameof(Get), new { id = r.Value!.DocumentId }, r.Value);
    }

    /// <summary>Các phiên bản của tài liệu (kể cả bản cũ).</summary>
    [HttpGet("{id:long}/versions")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Versions(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentVersionsQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : NotFound(new { error = r.Error });
    }

    public record TrashRequest(string Reason);

    /// <summary>Đề nghị đưa tài liệu vào thùng rác; chưa mất gì cho tới khi người có quyền duyệt.</summary>
    [HttpPost("{id:long}/trash-request")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> RequestTrash(long id, [FromBody] TrashRequest req, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new RequestDocumentTrashCommand(id, req.Reason ?? "", caller.UserKey), ct),
            AuditActions.DocumentTrashRequest, id, ct);
    }

    /// <summary>Duyệt yêu cầu xoá: tài liệu (cả các phiên bản) vào thùng rác và bị xoá vĩnh viễn sau 30 ngày nếu không khôi phục.</summary>
    [HttpPost("{id:long}/trash-approve")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Bearer)]
    public Task<IActionResult> ApproveTrash(long id, CancellationToken ct) => Decide(id, approve: true, AuditActions.DocumentTrashApprove, ct);

    /// <summary>Từ chối yêu cầu xoá (người gửi cũng rút lại được yêu cầu của mình).</summary>
    [HttpPost("{id:long}/trash-reject")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Bearer)]
    public Task<IActionResult> RejectTrash(long id, CancellationToken ct) => Decide(id, approve: false, AuditActions.DocumentTrashReject, ct);

    private async Task<IActionResult> Decide(long id, bool approve, string action, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new DecideDocumentTrashCommand(id, approve, caller.UserKey, TrashPolicy.CanApprove(caller)), ct),
            action, id, ct);
    }

    /// <summary>Thùng rác và yêu cầu xoá đang chờ duyệt; chỉ người duyệt thấy.</summary>
    [HttpGet("trash")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Bearer)]
    public async Task<IActionResult> Trash(CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var r = await sender.Send(new ListTrashQuery(TrashPolicy.CanApprove(caller)), ct);
        return r.IsSuccess ? Ok(r.Value) : StatusCode(StatusCodes.Status403Forbidden, new { error = r.Error });
    }

    /// <summary>Khôi phục tài liệu (cả các phiên bản) từ thùng rác.</summary>
    [HttpPost("{id:long}/restore")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Bearer)]
    public async Task<IActionResult> Restore(long id, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new RestoreDocumentCommand(id, TrashPolicy.CanApprove(caller)), ct),
            AuditActions.DocumentRestore, id, ct);
    }

    public record MoveRequest(long? FolderId);

    public record ShareRequest(List<string> Principals, bool ConfirmEveryone = false);

    /// <summary>Chuyển tài liệu sang thư mục khác (null = chưa phân loại); quyền kế thừa đổi theo.</summary>
    [HttpPost("{id:long}/move")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Move(long id, [FromBody] MoveRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new MoveDocumentCommand(id, req.FolderId), ct);
        if (!r.IsSuccess) return this.Fail(r.Error);

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, AuditActions.DocumentMove, $"folder {req.FolderId?.ToString() ?? "(chưa phân loại)"}", [], [id], ct);
        return NoContent();
    }

    /// <summary>Ai đang xem được tài liệu và vì lý do nào (thủ công, connector, chia sẻ, thư mục).</summary>
    [HttpGet("{id:long}/acl")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Acl(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentAclQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : this.Fail(r.Error);
    }

    /// <summary>Chia sẻ quyền xem cho người/phòng khác (không công khai). Gán <c>all:tenant</c> phải kèm <c>confirmEveryone = true</c>.</summary>
    [HttpPost("{id:long}/shares")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public Task<IActionResult> Share(long id, [FromBody] ShareRequest req, CancellationToken ct) => ShareAsync(id, req, revoke: false, ct);

    [HttpDelete("{id:long}/shares")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public Task<IActionResult> Unshare(long id, [FromBody] ShareRequest req, CancellationToken ct) => ShareAsync(id, req, revoke: true, ct);

    private async Task<IActionResult> ShareAsync(long id, ShareRequest req, bool revoke, CancellationToken ct)
    {
        var r = await sender.Send(new ShareDocumentCommand(req.Principals ?? [], DocumentId: id, Revoke: revoke, ConfirmEveryone: req.ConfirmEveryone), ct);
        if (!r.IsSuccess) return this.Fail(r.Error);

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, revoke ? AuditActions.DocumentUnshare : AuditActions.DocumentShare,
            string.Join(", ", req.Principals ?? []), [], [id], ct);
        return Ok(r.Value);
    }

    /// <summary>Xử lý lại tài liệu đang ở trạng thái Lỗi.</summary>
    [HttpPost("{id:long}/reprocess")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Reprocess(long id, CancellationToken ct) =>
        await Audited(await sender.Send(new ReprocessDocumentCommand(id), ct), AuditActions.DocumentReprocess, id, ct);

    private async Task<IActionResult> Audited(CleanArch.Application.Common.Result<bool> result, string action, long documentId, CancellationToken ct)
    {
        if (!result.IsSuccess)
            return result.Error switch
            {
                TrashErrors.NotFound => NotFound(new { error = result.Error }),
                TrashErrors.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
                _ => BadRequest(new { error = result.Error })
            };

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
