using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.WebAPI.Models.Requests.Documents;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Cổng nạp cho hệ thống ngoài bằng API key của từng connector Rest (FR-CON-003).</remarks>
[ApiController]
[Route("api/connectors/{connectorId:long}/documents")]
public class ConnectorsController(ISender sender) : ControllerBase
{
    public const string ApiKeyHeader = "X-Api-Key";

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload(long connectorId, [FromForm] UploadDocumentRequest req, CancellationToken ct)
    {
        var apiKey = Request.Headers[ApiKeyHeader].ToString();
        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, apiKey), ct);
        if (!auth.IsSuccess) return Unauthorized(new { error = auth.Error });

        await using var stream = req.File.OpenReadStream();
        var r = await sender.Send(new UploadDocumentCommand(
            req.File.FileName, stream, req.Title, ConnectorId: auth.Value, ExternalId: req.ExternalId, Acl: req.Acl), ct);
        return r.IsSuccess ? Accepted(r.Value) : BadRequest(new { error = r.Error });
    }
}
