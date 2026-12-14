namespace CleanArch.Application.Interfaces;

/// <summary>
/// Xác định danh tính và principal của người đang gọi (FR-ACL-005) từ nguồn đáng tin: JWT hoặc danh tính ký HMAC,
/// cộng bảng ánh xạ cấu hình tay. Tuyệt đối không tin trường do client tự khai (BR-ACL-05).
/// </summary>
public interface IPrincipalResolver
{
    Task<CallerIdentity> ResolveAsync(CancellationToken ct = default);
}
