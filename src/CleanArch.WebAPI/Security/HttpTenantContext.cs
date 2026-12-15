using CleanArch.Application.Interfaces;
using CleanArch.Domain.Entities;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// Tenant lấy từ claim <c>tenant</c> của danh tính đã xác thực (JWT hoặc danh tính ký), không đọc trường client tự khai.
/// Đã xác thực nhưng không có claim → tenant mặc định (tương thích dữ liệu cũ). Chưa xác thực → 0, không thấy dữ liệu nào.
/// Không có HTTP (worker nền) → chế độ hệ thống cho tới khi <see cref="Enter"/>.
/// </summary>
public class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private long? _entered;
    private bool _system;

    public bool IsSystem => _system || (_entered is null && accessor.HttpContext is null);

    public long TenantId
    {
        get
        {
            if (_entered is { } entered) return entered;
            var user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true) return 0;
            return long.TryParse(user.FindFirst(KvClaims.Tenant)?.Value, out var id) && id > 0 ? id : Tenant.DefaultId;
        }
    }

    public IDisposable Enter(long tenantId)
    {
        var (previous, previousSystem) = (_entered, _system);
        (_entered, _system) = (tenantId, false);
        return new Restore(() => (_entered, _system) = (previous, previousSystem));
    }

    public IDisposable EnterSystem()
    {
        var (previous, previousSystem) = (_entered, _system);
        _system = true;
        return new Restore(() => (_entered, _system) = (previous, previousSystem));
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private Action? _restore = restore;
        public void Dispose() => Interlocked.Exchange(ref _restore, null)?.Invoke();
    }
}
