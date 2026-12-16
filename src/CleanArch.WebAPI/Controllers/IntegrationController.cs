using CleanArch.Application.Security;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Application.UseCases.Integration;
using CleanArch.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CleanArch.WebAPI.Controllers;

/// <summary>
/// Hệ thống ngoài tự chẩn đoán kết nối: gửi khoá như khi gọi thật (5 header HMAC, hoặc <c>X-Connector-Id</c> + <c>X-Api-Key</c>)
/// và nhận về tenant, việc khoá làm được và các vấn đề cấu hình. Chỉ đọc; khoá sai chỉ lộ mã lỗi chung, không lộ khoá nào tồn tại.
/// </summary>
[ApiController]
[Route("api/integration")]
public class IntegrationController(ISender sender, SignedIdentityVerifier verifier, IOptions<AuthOptions> options) : ControllerBase
{
    public const string ConnectorIdHeader = "X-Connector-Id";

    [HttpGet("check")]
    public async Task<IActionResult> Check(CancellationToken ct) =>
        Request.Headers.ContainsKey(ConnectorIdHeader) ? await CheckConnectorKey(ct) : await CheckSignedIdentity(ct);

    private async Task<IActionResult> CheckSignedIdentity(CancellationToken ct)
    {
        var h = Request.Headers;
        var verified = verifier.Verify(h[SignedIdentityAuthenticationHandler.KeyIdHeader], h["X-Timestamp"], h["X-Identity-User"],
            h["X-Identity-Principals"], h["X-Signature"]);
        if (!verified.IsSuccess)
        {
            var code = verifier.Diagnose(h[SignedIdentityAuthenticationHandler.KeyIdHeader], h["X-Timestamp"], h["X-Identity-User"], h["X-Signature"]);
            return Unauthorized(IntegrationProblem.Signed(code, verifier));
        }

        var keyTenants = options.Value.SignedIdentity.KeyTenants;
        var tenantId = keyTenants.TryGetValue(h[SignedIdentityAuthenticationHandler.KeyIdHeader].ToString(), out var mapped) && mapped > 0
            ? mapped : Domain.Entities.Tenant.DefaultId;
        return await Status("signed-identity", tenantId, ["read", "embed-token"], ct);
    }

    private async Task<IActionResult> CheckConnectorKey(CancellationToken ct)
    {
        if (!long.TryParse(Request.Headers[ConnectorIdHeader], out var connectorId))
            return Unauthorized(IntegrationProblem.Connector());

        var auth = await sender.Send(new AuthenticateConnectorApiKeyQuery(connectorId, Request.Headers[ConnectorsController.ApiKeyHeader].ToString()), ct);
        if (!auth.IsSuccess) return Unauthorized(IntegrationProblem.Connector());

        // Authenticate đã Enter tenant của connector; lấy lại từ context qua query để khỏi lặp logic tra cứu.
        var tenantContext = HttpContext.RequestServices.GetRequiredService<Application.Interfaces.ITenantContext>();
        return await Status("connector-api-key", tenantContext.TenantId, ["push-documents", "push-principal-tree"], ct);
    }

    private async Task<IActionResult> Status(string credentialType, long tenantId, string[] canDo, CancellationToken ct)
    {
        var status = await sender.Send(new GetIntegrationStatusQuery(tenantId), ct);
        if (!status.IsSuccess) return Unauthorized(IntegrationProblem.Connector());
        return Ok(new { ok = true, credentialType, canDo, tenant = status.Value, serverTime = DateTimeOffset.UtcNow });
    }
}
