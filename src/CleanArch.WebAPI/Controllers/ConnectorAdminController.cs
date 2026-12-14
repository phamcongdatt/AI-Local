using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.WebAPI.Models.Requests.Connectors;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

/// <remarks>Quản trị connector (FR-CON-008): chỉ JWT role admin. Cổng nạp bằng API key nằm ở <see cref="ConnectorsController"/>.</remarks>
[ApiController]
[Route("api/connectors")]
[Authorize(Policy = AuthPolicies.Admin)]
public class ConnectorAdminController(ISender sender, IPrincipalResolver principals, AuditRecorder audit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok((await sender.Send(new ListConnectorsQuery(), ct)).Value);

    /// <summary>Tạo connector. Với loại Rest, API key rõ nằm trong response và sẽ không xem lại được.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateConnectorRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new CreateConnectorCommand(req.Name, req.Type, req.ConfigJson, req.WebhookUrl), ct);
        if (!r.IsSuccess) return BadRequest(new { error = r.Error });
        await RecordAsync(AuditActions.ConnectorCreate, r.Value!.Id, ct);
        return StatusCode(StatusCodes.Status201Created, r.Value);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateConnectorRequest req, CancellationToken ct) =>
        await MapAudited(await sender.Send(new UpdateConnectorCommand(id, req.Name, req.ConfigJson, req.WebhookUrl), ct),
            AuditActions.ConnectorUpdate, id, _ => new { id }, ct);

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct) =>
        await MapAudited(await sender.Send(new DeleteConnectorCommand(id), ct), AuditActions.ConnectorDelete, id, _ => new { id }, ct);

    /// <summary>Các lần chạy gần nhất của connector, mới nhất trước.</summary>
    [HttpGet("{id:long}/runs")]
    public async Task<IActionResult> Runs(long id, [FromQuery] int take = 20, CancellationToken ct = default) =>
        Map(await sender.Send(new ListConnectorRunsQuery(id, take), ct), r => r);

    [HttpPut("{id:long}/enabled")]
    public async Task<IActionResult> SetEnabled(long id, SetConnectorEnabledRequest req, CancellationToken ct) =>
        await MapAudited(await sender.Send(new SetConnectorEnabledCommand(id, req.IsEnabled), ct),
            AuditActions.ConnectorToggle, id, r => new { isEnabled = r }, ct);

    [HttpPost("{id:long}/test")]
    public async Task<IActionResult> Test(long id, CancellationToken ct) =>
        Map(await sender.Send(new TestConnectorCommand(id), ct), r => new { message = r });

    /// <summary>Quét ngay một connector kiểu kéo, không chờ chu kỳ của worker.</summary>
    [HttpPost("{id:long}/sync")]
    public async Task<IActionResult> Sync(long id, CancellationToken ct) =>
        Ok((await sender.Send(new RunConnectorSyncCommand(id), ct)).Value);

    [HttpPost("{id:long}/api-key")]
    public async Task<IActionResult> RotateApiKey(long id, CancellationToken ct) =>
        await MapAudited(await sender.Send(new RotateConnectorApiKeyCommand(id), ct),
            AuditActions.ConnectorRotateKey, id, r => new { apiKey = r }, ct);

    private async Task<IActionResult> MapAudited<T>(CleanArch.Application.Common.Result<T> result, string action,
        long connectorId, Func<T, object> ok, CancellationToken ct)
    {
        if (result.IsSuccess) await RecordAsync(action, connectorId, ct);
        return Map(result, ok);
    }

    private async Task RecordAsync(string action, long connectorId, CancellationToken ct)
    {
        var caller = await principals.ResolveAsync(ct);
        await audit.RecordAsync(caller.UserKey, action, $"connector:{connectorId}", [], [], ct);
    }

    private IActionResult Map<T>(CleanArch.Application.Common.Result<T> result, Func<T, object> ok) =>
        result.IsSuccess ? Ok(ok(result.Value!))
        : result.Error == SetConnectorEnabledCommandHandler.NotFound ? NotFound(new { error = result.Error })
        : BadRequest(new { error = result.Error });
}
