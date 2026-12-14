using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Documents.Commands;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.BackgroundServices;

/// <summary>Worker nền nạp tài liệu. Chỉ điều phối; mọi nghiệp vụ nằm ở các handler MediatR trong Application.</summary>
public class IngestWorker(IServiceScopeFactory scopes, IngestSignal signal, ILogger<IngestWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverStaleAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = false;
            try
            {
                processed = await ProcessNextAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi trong worker nạp tài liệu");
            }

            if (processed) continue;
            try { await signal.WaitAsync(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task RecoverStaleAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var recovered = await sender.Send(new RecoverStaleIngestJobsCommand(), ct);
            if (recovered.IsSuccess && recovered.Value > 0)
                logger.LogWarning("Đã phục hồi {Count} job nạp bị kẹt", recovered.Value);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Không phục hồi được job kẹt khi khởi động");
        }
    }

    /// <returns>true nếu vừa xử lý một job (nên quét tiếp ngay), false nếu hàng đợi trống.</returns>
    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var claimed = await sender.Send(new ClaimNextIngestJobCommand(), ct);
        if (!claimed.IsSuccess || claimed.Value is not { } jobId) return false;

        await sender.Send(new ProcessIngestJobCommand(jobId), ct);
        await NotifyAsync(sender, jobId, ct);
        return true;
    }

    /// <summary>Webhook chỉ là thông báo phụ: lỗi ở đây không được làm hỏng việc xử lý tài liệu.</summary>
    private async Task NotifyAsync(ISender sender, long jobId, CancellationToken ct)
    {
        try
        {
            await sender.Send(new NotifyDocumentProcessedCommand(jobId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Không gửi được webhook cho job {JobId}", jobId);
        }
    }
}
