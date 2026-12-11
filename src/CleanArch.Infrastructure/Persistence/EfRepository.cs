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
}
