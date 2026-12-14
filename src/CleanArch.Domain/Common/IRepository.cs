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

    /// <summary>Thêm nhiều bản ghi (chưa lưu; gọi IUnitOfWork.SaveChangesAsync).</summary>
    Task AddRangeAsync(IEnumerable<TEntity> entities, CancellationToken ct = default);
    /// <summary>Đếm bản ghi thoả điều kiện (chưa bị xoá mềm).</summary>
    Task<int> CountAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken ct = default);
    /// <summary>XOÁ CỨNG hàng loạt theo điều kiện, thực thi ngay tại DB (bỏ qua xoá mềm). Chỉ dùng cho dữ liệu dẫn xuất như chunk.</summary>
    Task<int> DeleteWhereAsync(Expression<Func<TEntity, bool>> filter, CancellationToken ct = default);
    /// <summary>Lấy danh sách chỉ đọc có projection, sắp xếp và phân trang tại DB.</summary>
    Task<List<TResult>> ListAsync<TResult, TKey>(Expression<Func<TEntity, bool>>? filter,
        Expression<Func<TEntity, TResult>> selector, Expression<Func<TEntity, TKey>> orderBy,
        int skip, int take, CancellationToken ct = default, bool descending = false);
}
