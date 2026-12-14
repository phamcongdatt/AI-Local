using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Audit;

/// <summary>Ghi nhật ký truy cập (KV-036). Lỗi ghi không bị nuốt: không ghi được audit thì yêu cầu thất bại.</summary>
public class AuditRecorder(IRepository<AuditLog> logs, IUnitOfWork uow, TimeProvider clock)
{
    private const int MaxQueryLength = 1000;

    public async Task RecordAsync(string? userKey, string action, string? query,
        IEnumerable<long> chunkIds, IEnumerable<long> documentIds, CancellationToken ct)
    {
        await logs.AddAsync(new AuditLog
        {
            At = clock.GetUtcNow().UtcDateTime,
            UserKey = string.IsNullOrWhiteSpace(userKey) ? CallerIdentity.Anonymous : userKey,
            Action = action,
            Query = query is { Length: > MaxQueryLength } ? query[..MaxQueryLength] : query,
            ChunkIds = string.Join(',', chunkIds.Distinct()),
            DocumentIds = string.Join(',', documentIds.Distinct())
        }, ct);
        await uow.SaveChangesAsync(ct);
    }
}
