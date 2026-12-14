using System.Threading.Channels;
using CleanArch.Application.Interfaces;

namespace CleanArch.Infrastructure.BackgroundServices;

/// <summary>Tín hiệu đánh thức worker: chứa tối đa 1 thông báo chờ, thông báo thừa bị bỏ.</summary>
public class IngestSignal : IIngestSignal
{
    private readonly Channel<bool> _channel =
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _channel.Writer.TryWrite(true);

    /// <summary>Chờ tín hiệu hoặc hết <paramref name="timeout"/>, tuỳ cái nào tới trước. Chỉ ném khi <paramref name="ct"/> bị huỷ.</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await _channel.Reader.ReadAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Hết giờ chờ: quay lại quét hàng đợi.
        }
    }
}
