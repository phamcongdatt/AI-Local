using System.Linq.Expressions;

namespace CleanArch.Domain.Common;

public interface IRepository<TEntity> where TEntity : BaseEntity
{
    Task<TEntity?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<List<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken ct = default);
    Task<bool> AnyAsync(Expression<Func<TEntity, bool>> filter, CancellationToken ct = default);
    Task AddAsync(TEntity entity, CancellationToken ct = default);
    void Update(TEntity entity);
    /// <summary>Xoá mềm (IsDeleted = true).</summary>
    void Remove(TEntity entity);
    /// <summary>Lấy 1 bản ghi chỉ đọc, chỉ select cột cần thiết (projection tại DB).</summary>
    Task<TResult?> FirstOrDefaultAsync<TResult>(Expression<Func<TEntity, bool>> filter,
        Expression<Func<TEntity, TResult>> selector, CancellationToken ct = default);
}
