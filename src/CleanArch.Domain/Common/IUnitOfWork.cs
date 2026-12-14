namespace CleanArch.Domain.Common;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Chạy <paramref name="work"/> trong một transaction (tương thích retry của DB). Lỗi thì rollback.
    /// <paramref name="work"/> có thể bị chạy lại khi lỗi tạm thời nên phải idempotent.
    /// </summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken ct = default);
}
