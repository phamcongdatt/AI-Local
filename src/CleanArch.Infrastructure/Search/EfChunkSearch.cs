using System.Linq.Expressions;
using System.Runtime.InteropServices;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.Infrastructure.Search;

/// <summary>
/// Cổng truy cập chunk duy nhất (FR-ACL-004): mọi truy vấn đều đi qua <see cref="Allowed"/> nên luôn lọc
/// phiên bản hiện hành + ACL ngay tại database, trước khi xếp hạng.
/// </summary>
public class EfChunkSearch(AppDbContext db, ITenantContext? tenant = null) : IChunkSearch
{
    /// <summary>Giới hạn ứng viên tải về để chấm điểm từ khoá trong bộ nhớ.</summary>
    private const int KeywordCandidateLimit = 500;
    /// <summary>
    /// Không dùng Vietnamese_CI_AI: collation đó coi ă â ê ô ơ ư đ là chữ cái riêng nên "luong" không khớp "lương".
    /// Latin1_General_CI_AI bỏ được mọi dấu tiếng Việt (kể cả đ), khớp việc người dùng hay gõ không dấu.
    /// </summary>
    private const string AccentInsensitiveCollation = "Latin1_General_CI_AI";

    public async Task<IReadOnlyList<ChunkHit>> KeywordSearchAsync(IReadOnlyCollection<string> principals,
        IReadOnlyList<string> terms, SearchFilter filter, int take, CancellationToken ct = default)
    {
        if (principals.Count == 0 || terms.Count == 0) return [];

        var candidates = await Allowed(principals, filter)
            .Where(AnyTermMatches(terms, db.Database.IsSqlServer()))
            .OrderBy(c => c.Id).Take(KeywordCandidateLimit)
            .Select(c => new { c.Id, c.DocumentId, c.Document!.Title, c.PageNumber, c.Ordinal, c.Text })
            .ToListAsync(ct);

        // SQL chỉ chọn ứng viên chứa ít nhất một từ; xếp hạng theo số từ khớp, so sánh không dấu.
        var plainTerms = terms.Select(TextNormalizer.RemoveDiacritics).ToList();
        return candidates
            .Select(c =>
            {
                // Người dùng biết tên tài liệu hơn nội dung bên trong, nên tiêu đề cũng được tính như nội dung.
                var plainTitle = TextNormalizer.RemoveDiacritics(c.Title).ToLowerInvariant();
                var plainText = TextNormalizer.RemoveDiacritics(c.Text).ToLowerInvariant();
                return (Chunk: c, Matched: plainTerms.Count(t =>
                    plainTitle.Contains(t, StringComparison.Ordinal) || TextNormalizer.ContainsWord(plainText, t)));
            })
            .Where(x => x.Matched > 0)
            .OrderByDescending(x => x.Matched).ThenBy(x => x.Chunk.DocumentId).ThenBy(x => x.Chunk.Ordinal)
            .Take(take)
            .Select(x => new ChunkHit(x.Chunk.Id, x.Chunk.DocumentId, x.Chunk.Title, x.Chunk.PageNumber,
                x.Chunk.Ordinal, x.Chunk.Text, (double)x.Matched / terms.Count))
            .ToList();
    }

    public async Task<IReadOnlyList<ChunkHit>> VectorSearchAsync(IReadOnlyCollection<string> principals,
        float[] queryVector, SearchFilter filter, int take, float minScore, CancellationToken ct = default)
    {
        if (principals.Count == 0 || queryVector.Length == 0) return [];

        var rows = await Allowed(principals, filter).Select(c => new { c.Id, c.Embedding }).ToListAsync(ct);
        var queryNorm = Norm(queryVector);

        var top = rows
            .Select(r => (r.Id, Score: Cosine(queryVector, queryNorm, r.Embedding)))
            .Where(x => x.Score >= minScore)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Id)
            .Take(take).ToList();
        if (top.Count == 0) return [];

        // Tải nội dung qua chính cổng Allowed, không có đường tắt bỏ qua ACL.
        var ids = top.Select(x => x.Id).ToArray();
        var details = await Allowed(principals, filter).Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, c.DocumentId, c.Document!.Title, c.PageNumber, c.Ordinal, c.Text })
            .ToDictionaryAsync(c => c.Id, ct);

        return top.Where(x => details.ContainsKey(x.Id)).Select(x =>
        {
            var c = details[x.Id];
            return new ChunkHit(c.Id, c.DocumentId, c.Title, c.PageNumber, c.Ordinal, c.Text, x.Score);
        }).ToList();
    }

    private IQueryable<DocumentChunk> Allowed(IReadOnlyCollection<string> principals, SearchFilter filter)
    {
        var allowedPrincipals = principals.ToArray();
        var q = db.DocumentChunks.AsNoTracking().Where(c => c.Document!.IsCurrent && !c.Document.IsDeleted);

        // Cách ly tenant: ngoài query filter của DbContext còn ràng buộc tường minh ở cổng duy nhất này (phòng thủ nhiều lớp).
        if (tenant is { IsSystem: false } scope)
        {
            var tenantId = scope.TenantId;
            q = q.Where(c => c.Document!.TenantId == tenantId);
        }

        // Admin xem mọi tài liệu hiện hành; người khác phải có principal giao với ACL của tài liệu.
        if (!filter.AllDocuments)
            q = q.Where(c => db.DocumentAcls.Any(a => a.DocumentId == c.DocumentId && allowedPrincipals.Contains(a.Principal)));

        if (filter.ConnectorId is { } connectorId) q = q.Where(c => c.Document!.ConnectorId == connectorId);
        if (filter.MimeType is { } mime) q = q.Where(c => c.Document!.MimeType == mime);
        if (filter.From is { } from) q = q.Where(c => c.Document!.CreatedAt >= from);
        if (filter.To is { } to) q = q.Where(c => c.Document!.CreatedAt <= to);
        return q;
    }

    /// <summary>OR của <c>(Text hoặc Title) LIKE %từ%</c>; trên SQL Server dùng collation không phân biệt hoa/thường và dấu.</summary>
    private static Expression<Func<DocumentChunk, bool>> AnyTermMatches(IReadOnlyList<string> terms, bool sqlServer)
    {
        Expression<Func<DocumentChunk, bool>>? combined = null;
        foreach (var term in terms)
        {
            var pattern = $"%{term}%";
            Expression<Func<DocumentChunk, bool>> one = sqlServer
                ? c => EF.Functions.Like(EF.Functions.Collate(c.Text, AccentInsensitiveCollation), pattern)
                    || EF.Functions.Like(EF.Functions.Collate(c.Document!.Title, AccentInsensitiveCollation), pattern)
                : c => EF.Functions.Like(c.Text, pattern) || EF.Functions.Like(c.Document!.Title, pattern);
            combined = combined is null ? one : OrElse(combined, one);
        }
        return combined!;
    }

    private static Expression<Func<DocumentChunk, bool>> OrElse(
        Expression<Func<DocumentChunk, bool>> left, Expression<Func<DocumentChunk, bool>> right)
    {
        var parameter = left.Parameters[0];
        var rightBody = new ParameterReplacer(right.Parameters[0], parameter).Visit(right.Body);
        return Expression.Lambda<Func<DocumentChunk, bool>>(Expression.OrElse(left.Body, rightBody), parameter);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    private static float Norm(ReadOnlySpan<float> v)
    {
        double sum = 0;
        foreach (var x in v) sum += (double)x * x;
        return (float)Math.Sqrt(sum);
    }

    private static float Cosine(float[] query, float queryNorm, byte[] embedding)
    {
        var other = MemoryMarshal.Cast<byte, float>(embedding);
        if (other.Length != query.Length || queryNorm == 0) return float.NegativeInfinity; // vector lệch chiều thì bỏ qua

        double dot = 0, sumSquares = 0;
        for (var i = 0; i < query.Length; i++)
        {
            dot += (double)query[i] * other[i];
            sumSquares += (double)other[i] * other[i];
        }
        return sumSquares == 0 ? float.NegativeInfinity : (float)(dot / (queryNorm * Math.Sqrt(sumSquares)));
    }
}
