namespace CleanArch.Domain.Common;

/// <summary>Thực thể thuộc một tenant: AppDbContext tự lọc theo tenant hiện hành và tự gán <see cref="TenantId"/> khi thêm mới.</summary>
public interface ITenantScoped
{
    long TenantId { get; set; }
}
