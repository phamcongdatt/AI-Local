namespace CleanArch.Application.Interfaces;

/// <summary>Báo cho worker nền biết có job mới để xử lý ngay, không phải chờ lần quét kế tiếp.</summary>
public interface IIngestSignal
{
    void Notify();
}
