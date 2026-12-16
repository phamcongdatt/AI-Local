using System.Linq.Expressions;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.Infrastructure.Persistence;

public class DocumentTrashStore(AppDbContext db, ITenantContext? tenant = null) : IDocumentTrashStore
{
    public Task<List<Document>> FindTrashedAsync(Expression<Func<Document, bool>>? filter, CancellationToken ct = default)
    {
        // Bỏ query filter (để thấy tài liệu IsDeleted) thì phải tự ràng buộc tenant ở đây.
        var q = db.Documents.IgnoreQueryFilters().Where(d => d.IsDeleted && d.TrashedAt != null);
        if (tenant is { IsSystem: false } scope)
        {
            var tenantId = scope.TenantId;
            q = q.Where(d => d.TenantId == tenantId);
        }
        if (filter is not null) q = q.Where(filter);
        return q.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> PurgeAsync(IReadOnlyCollection<Document> documents, CancellationToken ct = default)
    {
        var paths = documents.Select(d => d.FilePath).Distinct().ToList();
        var ids = documents.Select(d => d.Id).ToHashSet();

        // Xoá cứng thật sự (không qua cờ IsDeleted); đoạn trích, ACL và job đi theo khoá ngoại cascade.
        db.Documents.RemoveRange(documents);
        await db.SaveChangesAsync(ct);

        // File lưu theo nội dung nên có thể được tài liệu khác (kể cả tenant khác, bản cũ, thùng rác) dùng chung.
        var stillUsed = await db.Documents.IgnoreQueryFilters().Where(d => paths.Contains(d.FilePath) && !ids.Contains(d.Id))
            .Select(d => d.FilePath).Distinct().ToListAsync(ct);
        return paths.Except(stillUsed).ToList();
    }
}
