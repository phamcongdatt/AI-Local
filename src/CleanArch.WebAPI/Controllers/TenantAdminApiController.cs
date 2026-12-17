using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Domain.Entities;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Controllers;

/// <summary>
/// API quản lý dữ liệu của tenant cho máy chủ của hệ thống ngoài (chữ ký HMAC), để họ tự dựng giao diện quản lý thay vì dùng giao diện Vault.
/// Mặc định tắt: keyId phải được liệt kê ở <see cref="SignedIdentityOptions.TenantApiKeys"/>. Tenant do keyId đã xác thực quyết định.
/// Không có xoá vĩnh viễn: việc đó chỉ do giao diện Vault hoặc tự động hết hạn thùng rác. Duyệt/khôi phục thùng rác đòi chữ ký khai
/// <see cref="TrashPolicy.ApproverPrincipal"/> và vẫn bắt người duyệt khác người yêu cầu.
/// </summary>
[ApiController]
[Route("api/external")]
[Authorize(AuthenticationSchemes = AuthSchemes.Signed)]
public class TenantAdminApiController(ISender sender, IPrincipalResolver principals, AuditRecorder audit, IOptions<AuthOptions> options)
    : ControllerBase, IAsyncActionFilter
{
    public const string Denied = "Khoá này không được dùng API quản lý tenant.";

    public record TrashRequestBody(string? Reason);

    async Task IAsyncActionFilter.OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!options.Value.SignedIdentity.TenantApiKeys.Contains(KeyId, StringComparer.Ordinal))
        {
            context.Result = StatusCode(StatusCodes.Status403Forbidden, new { error = Denied });
            return;
        }

        // Tenant bị khoá hoặc không tồn tại → resolver trả danh tính rỗng.
        if ((await principals.ResolveAsync(context.HttpContext.RequestAborted)).UserKey == CallerIdentity.Anonymous)
        {
            context.Result = Unauthorized(new { error = "Danh tính không hợp lệ." });
            return;
        }
        await next();
    }

    private string KeyId => Request.Headers[SignedIdentityAuthenticationHandler.KeyIdHeader].ToString();

    [HttpGet("documents")]
    public async Task<IActionResult> List([FromQuery] DocumentStatus? status, [FromQuery] long? connectorId,
        [FromQuery] string? title, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok((await sender.Send(new ListDocumentsQuery(status, connectorId, title, page, pageSize), ct)).Value);

    /// <summary>Cây tài liệu theo phòng ban, đầy đủ cho tenant (không lọc theo người).</summary>
    [HttpGet("documents/tree")]
    public async Task<IActionResult> Tree(CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return Ok((await sender.Send(new GetDocumentTreeQuery(caller.Principals, IsAdmin: true), ct)).Value);
    }

    [HttpGet("documents/{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentByIdQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : NotFound(new { error = r.Error });
    }

    [HttpGet("documents/{id:long}/versions")]
    public async Task<IActionResult> Versions(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentVersionsQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : NotFound(new { error = r.Error });
    }

    [HttpPost("documents/{id:long}/reprocess")]
    public async Task<IActionResult> Reprocess(long id, CancellationToken ct) =>
        await Audited(await sender.Send(new ReprocessDocumentCommand(id), ct), AuditActions.DocumentReprocess, id, ct);

    [HttpPost("documents/{id:long}/trash-request")]
    public async Task<IActionResult> RequestTrash(long id, [FromBody] TrashRequestBody req, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new RequestDocumentTrashCommand(id, req.Reason ?? "", caller.UserKey), ct),
            AuditActions.DocumentTrashRequest, id, ct);
    }

    [HttpPost("documents/{id:long}/trash-approve")]
    public Task<IActionResult> ApproveTrash(long id, CancellationToken ct) => Decide(id, approve: true, AuditActions.DocumentTrashApprove, ct);

    [HttpPost("documents/{id:long}/trash-reject")]
    public Task<IActionResult> RejectTrash(long id, CancellationToken ct) => Decide(id, approve: false, AuditActions.DocumentTrashReject, ct);

    [HttpGet("trash")]
    public async Task<IActionResult> Trash(CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        var r = await sender.Send(new ListTrashQuery(TrashPolicy.CanApprove(caller)), ct);
        return r.IsSuccess ? Ok(r.Value) : StatusCode(StatusCodes.Status403Forbidden, new { error = r.Error });
    }

    [HttpPost("documents/{id:long}/restore")]
    public async Task<IActionResult> Restore(long id, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new RestoreDocumentCommand(id, TrashPolicy.CanApprove(caller)), ct),
            AuditActions.DocumentRestore, id, ct);
    }

    [HttpGet("principal-edges")]
    public async Task<IActionResult> PrincipalEdges(CancellationToken ct) =>
        Ok((await sender.Send(new ListPrincipalEdgesQuery(), ct)).Value);

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] string? userKey, [FromQuery] string? action,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var r = await sender.Send(new ListAuditLogsQuery(userKey, action, from, to, page, pageSize), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }

    private async Task<IActionResult> Decide(long id, bool approve, string action, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return await Audited(await sender.Send(new DecideDocumentTrashCommand(id, approve, caller.UserKey, TrashPolicy.CanApprove(caller)), ct),
            action, id, ct);
    }

    /// <summary>Ghi nhật ký kèm nguồn gọi (keyId) để phân biệt với thao tác trên giao diện Vault.</summary>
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
        await audit.RecordAsync(caller.UserKey, action, $"api:{KeyId}", [], [documentId], ct);
        return NoContent();
    }
}
