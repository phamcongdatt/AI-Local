using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.Application.UseCases.Folders;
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
/// Không có xoá vĩnh viễn (chỉ tự động hết hạn thùng rác) và không có duyệt xoá (chỉ admin trên giao diện Vault); hệ thống ngoài xoá tài liệu
/// qua API connector, khôi phục qua đây.
/// </summary>
[ApiController]
[Route("api/external")]
[Authorize(AuthenticationSchemes = AuthSchemes.Signed)]
public class TenantAdminApiController(ISender sender, IPrincipalResolver principals, AuditRecorder audit, IOptions<AuthOptions> options)
    : ControllerBase, IAsyncActionFilter
{
    public const string Denied = "Khoá này không được dùng API quản lý tenant.";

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

    /// <summary>Thùng rác (tài liệu do hệ thống ngoài xoá nằm đây 30 ngày). Khoá đã bật được xem; không có yêu cầu duyệt nào ở đường này.</summary>
    [HttpGet("trash")]
    public async Task<IActionResult> Trash(CancellationToken ct)
    {
        var r = await sender.Send(new ListTrashQuery(CanApprove: true), ct);
        return Ok(r.Value);
    }

    /// <summary>Khôi phục chỉ là hoàn tác việc xoá nên khoá đã bật được làm; xoá vĩnh viễn thì không có API nào.</summary>
    [HttpPost("documents/{id:long}/restore")]
    public async Task<IActionResult> Restore(long id, CancellationToken ct) =>
        await Audited(await sender.Send(new RestoreDocumentCommand(id, CanApprove: true), ct), AuditActions.DocumentRestore, id, ct);

    /// <summary>Cây Kho → Thư mục → Tài liệu, đầy đủ cho tenant (không lọc theo người).</summary>
    [HttpGet("library/tree")]
    public async Task<IActionResult> LibraryTree(CancellationToken ct) =>
        Ok((await sender.Send(new GetLibraryTreeQuery([], IsAdmin: true), ct)).Value);

    /// <summary>Ai đang xem được tài liệu và vì lý do nào.</summary>
    [HttpGet("documents/{id:long}/acl")]
    public async Task<IActionResult> DocumentAcl(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetDocumentAclQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : this.Fail(r.Error);
    }

    public record ShareBody(List<string> Principals, bool ConfirmEveryone = false);

    /// <summary>Chia sẻ thêm quyền xem tài liệu cho người/phòng khác (không công khai); ai được bấm do hệ thống ngoài quyết.</summary>
    [HttpPost("documents/{id:long}/shares")]
    public Task<IActionResult> Share(long id, [FromBody] ShareBody body, CancellationToken ct) => ShareAsync(id, body, revoke: false, ct);

    [HttpDelete("documents/{id:long}/shares")]
    public Task<IActionResult> Unshare(long id, [FromBody] ShareBody body, CancellationToken ct) => ShareAsync(id, body, revoke: true, ct);

    private async Task<IActionResult> ShareAsync(long id, ShareBody body, bool revoke, CancellationToken ct)
    {
        var r = await sender.Send(new ShareDocumentCommand(body.Principals ?? [], DocumentId: id, Revoke: revoke, ConfirmEveryone: body.ConfirmEveryone), ct);
        if (!r.IsSuccess) return this.Fail(r.Error);

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, revoke ? AuditActions.DocumentUnshare : AuditActions.DocumentShare,
            $"api:{KeyId} {string.Join(", ", body.Principals ?? [])}", [], [id], ct);
        return Ok(r.Value);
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
