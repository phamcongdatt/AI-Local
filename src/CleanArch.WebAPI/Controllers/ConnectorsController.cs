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

    private const int MaxRequestedByLength = 100;

    /// <param name="RequestedBy">Tên người bấm xoá bên hệ thống khách (không bắt buộc); chỉ ghi vào nhật ký, Vault không kiểm chứng.</param>
    public record ConnectorTrashRequest(string ExternalId, string Reason, string? RequestedBy = null);

    /// <summary>
    /// Hệ thống khách xoá tài liệu đã đẩy lên (theo <c>externalId</c> của họ). Ai được bấm xoá do hệ thống khách quyết; Vault đưa tài liệu
    /// (cả các phiên bản) vào thùng rác ngay, giữ 30 ngày và khôi phục được. Connector không xoá vĩnh viễn được.
    /// </summary>
    [HttpPost("~/api/connectors/{connectorId:long}/trash-requests")]
    public async Task<IActionResult> RequestTrash(long connectorId, [FromBody] ConnectorTrashRequest req, CancellationToken ct)
    {
        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, Request.Headers[ApiKeyHeader].ToString()), ct);
        if (!auth.IsSuccess) return Unauthorized(IntegrationProblem.Connector());

        var r = await sender.Send(new TrashDocumentByExternalIdCommand(auth.Value, req.ExternalId, req.Reason), ct);
        if (!r.IsSuccess)
            return r.Error == TrashErrors.NotFound ? NotFound(new { error = r.Error }) : BadRequest(new { error = r.Error });

        var by = req.RequestedBy?.Trim();
        var detail = string.IsNullOrEmpty(by)
            ? req.ExternalId
            : $"{req.ExternalId} (bởi {(by.Length > MaxRequestedByLength ? by[..MaxRequestedByLength] : by)})";
        await audit.RecordAsync(TrashDocumentByExternalIdCommandHandler.RequesterOf(connectorId), AuditActions.DocumentTrashApprove,
            detail, [], [r.Value], ct);
        return Accepted(new { documentId = r.Value });
    }
}
