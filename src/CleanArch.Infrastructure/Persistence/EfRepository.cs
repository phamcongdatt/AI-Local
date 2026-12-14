using System.Linq.Expressions;
using CleanArch.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.Infrastructure.Persistence;

public class EfRepository<TEntity>(AppDbContext db) : IRepository<TEntity> where TEntity : BaseEntity
{
    protected DbSet<TEntity> Set => db.Set<TEntity>();

    public Task<TEntity?> GetByIdAsync(long id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<List<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken ct = default)
    {
        var q = Set.AsNoTracking();
        if (filter is not null) q = q.Where(filter);
        return q.ToListAsync(ct);
    }

    public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> filter, CancellationToken ct = default) =>
        Set.AnyAsync(filter, ct);

    public async Task AddAsync(TEntity entity, CancellationToken ct = default) =>
        await Set.AddAsync(entity, ct);

    public void Update(TEntity entity)
    {
        entity.LastModifiedAt = DateTime.UtcNow;

        // Entity đang được context theo dõi: EF tự ghi đúng các cột đã đổi. Gọi Set.Update sẽ đánh dấu TẤT CẢ cột
        // là đã sửa và ghi đè thay đổi của request khác (ví dụ worker ghi đè IsCurrent vừa bị hạ ở phiên bản mới).
        // Chỉ entity rời (Detached) mới cần gắn vào context.
        if (db.Entry(entity).State == EntityState.Detached)
            Set.Update(entity);
    }

    public void Remove(TEntity entity)
    {
        entity.IsDeleted = true;
        Update(entity);
    }

    public Task<TResult?> FirstOrDefaultAsync<TResult>(Expression<Func<TEntity, bool>> filter,
        Expression<Func<TEntity, TResult>> selector, CancellationToken ct = default) =>
        Set.AsNoTracking().Where(filter).Select(selector).FirstOrDefaultAsync(ct);

    public Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken ct = default) =>
        Set.AddRangeAsync(entities, ct);

    public Task<int> CountAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken ct = default) =>
        filter is null ? Set.CountAsync(ct) : Set.CountAsync(filter, ct);

    public Task<int> DeleteWhereAsync(Expression<Func<TEntity, bool>> filter, CancellationToken ct = default) =>
        Set.Where(filter).ExecuteDeleteAsync(ct);

    public Task<List<TResult>> ListAsync<TResult, TKey>(Expression<Func<TEntity, bool>>? filter,
        Expression<Func<TEntity, TResult>> selector, Expression<Func<TEntity, TKey>> orderBy,
        int skip, int take, CancellationToken ct = default, bool descending = false)
    {
        var q = Set.AsNoTracking();
        if (filter is not null) q = q.Where(filter);
        var ordered = descending ? q.OrderByDescending(orderBy) : q.OrderBy(orderBy);
        return ordered.Skip(skip).Take(take).Select(selector).ToListAsync(ct);
    }
}
