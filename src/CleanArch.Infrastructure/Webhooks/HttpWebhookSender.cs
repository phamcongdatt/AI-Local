using System.Net.Http.Json;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleanArch.Infrastructure.Webhooks;

public class HttpWebhookSender(IHttpClientFactory httpClients, IOptions<WebhookOptions> options, ILogger<HttpWebhookSender> logger)
    : IWebhookSender
{
    public const string ClientName = "webhook";

    public async Task<Result<bool>> SendAsync(string url, object payload, CancellationToken ct = default)
    {
        var o = options.Value;
        if (!o.Enabled) return Result<bool>.Success(false);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return Result<bool>.Failure("Địa chỉ webhook không hợp lệ.");

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(o.TimeoutSeconds));

            var client = httpClients.CreateClient(ClientName);
            using var response = await client.PostAsJsonAsync(uri, payload, timeout.Token);
            if (response.IsSuccessStatusCode) return Result<bool>.Success(true);

            logger.LogWarning("Webhook {Host} trả {Status}", uri.Host, (int)response.StatusCode);
            return Result<bool>.Failure($"Webhook trả mã {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Không gọi được webhook {Host}", uri.Host);
            return Result<bool>.Failure("Không gọi được webhook.");
        }
    }
}
