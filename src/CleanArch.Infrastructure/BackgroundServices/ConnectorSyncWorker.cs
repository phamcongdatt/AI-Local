using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Infrastructure.Options;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleanArch.Infrastructure.BackgroundServices;

/// <summary>Worker nền quét định kỳ các connector. Chỉ điều phối; nghiệp vụ nằm ở <see cref="RunConnectorSyncCommand"/>.</summary>
public class ConnectorSyncWorker(
    IServiceScopeFactory scopes, IOptions<ConnectorSyncOptions> options, ILogger<ConnectorSyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!o.Enabled)
        {
            logger.LogInformation("Quét connector tự động đang tắt (ConnectorSync:Enabled = false)");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(o.IntervalSeconds));
        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dừng ứng dụng.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var result = await sender.Send(new RunConnectorSyncCommand(), ct);

            foreach (var r in result.Value ?? [])
            {
                if (r.Error is not null)
                    logger.LogWarning("Connector {ConnectorId} lỗi: {Error}", r.ConnectorId, r.Error);
                else if (r.Ingested > 0 || r.Failed > 0)
                    logger.LogInformation("Connector {ConnectorId}: nạp {Ingested}, bỏ qua {Skipped}, lỗi {Failed}",
                        r.ConnectorId, r.Ingested, r.Skipped, r.Failed);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Lỗi trong worker quét connector");
        }
    }
}
