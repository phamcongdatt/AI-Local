using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Folders;
using CleanArch.Domain.Entities;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>
/// Kho → thư mục → tài liệu. Xem cây theo quyền của người gọi; tạo kho/thư mục và đặt quyền là việc của quản trị Vault
/// (hệ thống ngoài làm qua connector: tài liệu kèm <c>path</c>, hoặc <c>PUT /api/connectors/{id}/folder-acl</c>).
/// </remarks>
[ApiController]
[Route("api/folders")]
public class FoldersController(ISender sender, IPrincipalResolver principals, AuditRecorder audit) : ControllerBase
{
    public record CreateFolderRequest(long? ParentId, string Name, FolderKind Kind = FolderKind.Other);

    public record FolderAclRequest(List<string> Principals, bool ConfirmEveryone = false);

    [HttpGet("tree")]
    [Authorize(AuthenticationSchemes = AuthSchemes.Any)]
    public async Task<IActionResult> Tree(CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        return Ok((await sender.Send(new GetLibraryTreeQuery(caller.Principals, caller.IsAdmin), ct)).Value);
    }

    [HttpPost]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> Create([FromBody] CreateFolderRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new CreateFolderCommand(req.ParentId, req.Name ?? "", req.Kind), ct);
        if (!r.IsSuccess) return this.Fail(r.Error);

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, AuditActions.FolderCreate, $"{req.Name} (folder {r.Value})", [], [], ct);
        return Ok(new { id = r.Value });
    }

    /// <summary>Đặt lại toàn bộ quyền xem của thư mục. Gán <c>all:tenant</c> (mọi người) phải kèm <c>confirmEveryone = true</c>.</summary>
    [HttpPut("{id:long}/acl")]
    [Authorize(Policy = AuthPolicies.Admin)]
    public async Task<IActionResult> SetAcl(long id, [FromBody] FolderAclRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new SetFolderAclCommand(req.Principals ?? [], FolderId: id, ConfirmEveryone: req.ConfirmEveryone), ct);
        if (!r.IsSuccess) return this.Fail(r.Error);

        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, AuditActions.FolderAcl, $"folder {id}: {string.Join(", ", req.Principals ?? [])}", [], [], ct);
        return NoContent();
    }
}
