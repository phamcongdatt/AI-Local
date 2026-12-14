using CleanArch.Application.Common;

namespace CleanArch.Application.Interfaces;

/// <summary>Gọi webhook báo cho hệ thống ngoài (FR-CON-003). Mặc định tắt vì hệ thống chạy không ra mạng ngoài (AC-05).</summary>
public interface IWebhookSender
{
    /// <returns>Success(true) đã gửi; Success(false) bị bỏ qua vì tính năng đang tắt; Failure nếu gọi lỗi.</returns>
    Task<Result<bool>> SendAsync(string url, object payload, CancellationToken ct = default);
}
