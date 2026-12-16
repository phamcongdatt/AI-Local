using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Documents.Trash;
using CleanArch.WebAPI.Models.Requests.Acl;
using CleanArch.WebAPI.Models.Requests.Documents;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Cổng nạp cho hệ thống ngoài bằng API key của từng connector Rest (FR-CON-003).</remarks>
[ApiController]
[Route("api/connectors/{connectorId:long}/documents")]
public class ConnectorsController(ISender sender, AuditRecorder audit) : ControllerBase
{
    public const string ApiKeyHeader = "X-Api-Key";

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload(long connectorId, [FromForm] UploadDocumentRequest req, CancellationToken ct)
    {
        var apiKey = Request.Headers[ApiKeyHeader].ToString();
        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, apiKey), ct);
        if (!auth.IsSuccess) return Unauthorized(IntegrationProblem.Connector());

        await using var stream = req.File.OpenReadStream();
        var r = await sender.Send(new UploadDocumentCommand(
            req.File.FileName, stream, req.Title, ConnectorId: auth.Value, ExternalId: req.ExternalId, Acl: req.Acl), ct);
        if (!r.IsSuccess) return BadRequest(new { error = r.Error });

        await audit.RecordUploadAsync($"connector:{connectorId}", req.File.FileName, req.ExternalId, r.Value!, ct);
        return Accepted(r.Value);
    }

    /// <summary>
    /// Hệ thống khách đẩy cây phân quyền (con → cha) của họ sang, thay toàn bộ cây của tenant mà connector thuộc về.
    /// Cùng API key với cổng nạp tài liệu; tenant do connector quyết định.
    /// </summary>
    [HttpPut("~/api/connectors/{connectorId:long}/principal-edges")]
    public async Task<IActionResult> ReplacePrincipalEdges(long connectorId, [FromBody] ReplacePrincipalEdgesRequest req, CancellationToken ct)
    {
        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, Request.Headers[ApiKeyHeader].ToString()), ct);
        if (!auth.IsSuccess) return Unauthorized(IntegrationProblem.Connector());

        var r = await sender.Send(new ReplacePrincipalEdgesCommand(req.ToEdgeDtos(), req.ToNodeDtos()), ct);
        return r.IsSuccess ? Ok(r.Value) : BadRequest(new { error = r.Error });
    }

    public record ConnectorTrashRequest(string ExternalId, string Reason);

    /// <summary>
    /// Hệ thống khách đề nghị xoá tài liệu đã đẩy lên (theo <c>externalId</c> của họ). Chỉ tạo yêu cầu chờ duyệt: người duyệt
    /// trong tenant (quản trị hoặc <c>role:doc-approver</c>) quyết định ở giao diện Vault; connector không tự xoá được.
    /// </summary>
    [HttpPost("~/api/connectors/{connectorId:long}/trash-requests")]
    public async Task<IActionResult> RequestTrash(long connectorId, [FromBody] ConnectorTrashRequest req, CancellationToken ct)
    {
        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, Request.Headers[ApiKeyHeader].ToString()), ct);
        if (!auth.IsSuccess) return Unauthorized(IntegrationProblem.Connector());

        var r = await sender.Send(new RequestDocumentTrashByExternalIdCommand(auth.Value, req.ExternalId, req.Reason), ct);
        if (!r.IsSuccess)
            return r.Error == TrashErrors.NotFound ? NotFound(new { error = r.Error }) : BadRequest(new { error = r.Error });

        await audit.RecordAsync(RequestDocumentTrashByExternalIdCommandHandler.RequesterOf(connectorId), AuditActions.DocumentTrashRequest,
            req.ExternalId, [], [r.Value], ct);
        return Accepted(new { documentId = r.Value });
    }
}
