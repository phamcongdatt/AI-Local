using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CleanArch.Infrastructure.Ai;

public class OllamaHealthCheck(IHttpClientFactory httpFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            using var http = httpFactory.CreateClient(AiServiceCollectionExtensions.HttpClientName);
            using var response = await http.GetAsync("api/tags", ct);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"Ollama trả về {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return HealthCheckResult.Unhealthy("Không kết nối được Ollama.", ex);
        }
    }
}
