namespace CleanArch.Application.Interfaces;

/// <param name="UserKey">Định danh người gọi (chữ thường); <c>anonymous</c> nếu chưa xác thực.</param>
/// <param name="Principals">Tập principal đã chuẩn hoá dùng để lọc ACL.</param>
/// <param name="IsAdmin">Quản trị viên (JWT role admin đã xác thực): được xem mọi tài liệu hiện hành, không phụ thuộc ACL.</param>
public record CallerIdentity(string UserKey, IReadOnlyCollection<string> Principals, bool IsAdmin = false)
{
    public const string Anonymous = "anonymous";
    public static CallerIdentity None { get; } = new(Anonymous, []);
}
