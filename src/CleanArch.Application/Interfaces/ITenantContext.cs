namespace CleanArch.Application.Interfaces;

/// <summary>
/// Tenant của yêu cầu đang xử lý. Lấy từ danh tính đã xác thực (claim <c>tenant</c>), không bao giờ từ trường client tự khai.
/// Tiến trình nền (không có HTTP) ở chế độ hệ thống: thấy mọi tenant cho tới khi <see cref="Enter"/> một tenant cụ thể.
/// </summary>
public interface ITenantContext
{
    /// <summary>Tenant hiện hành; 0 nghĩa là chưa xác định được (không khớp tenant nào nên không thấy dữ liệu nào).</summary>
    long TenantId { get; }

    /// <summary>true = không giới hạn theo tenant (worker nền, thao tác hệ thống).</summary>
    bool IsSystem { get; }

    /// <summary>Làm việc trong phạm vi một tenant cho tới khi Dispose (hoặc hết scope nếu không Dispose).</summary>
    IDisposable Enter(long tenantId);

    /// <summary>Tạm thời bỏ giới hạn tenant, chỉ dùng cho tra cứu trước khi biết tenant (ví dụ xác thực API key connector).</summary>
    IDisposable EnterSystem();
}
