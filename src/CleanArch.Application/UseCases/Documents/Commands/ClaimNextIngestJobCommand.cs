using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <summary>Lấy job Pending cũ nhất đã tới hạn và chuyển sang Processing. Value = null nếu không có việc.</summary>
public record ClaimNextIngestJobCommand : IRequest<Result<long?>>;

/// <remarks>Giả định chỉ có MỘT worker chạy; nếu mở rộng nhiều worker cần claim nguyên tử ở DB.</remarks>
public class ClaimNextIngestJobCommandHandler(
    IRepository<IngestJob> jobs,
    IRepository<Document> documents,
    IUnitOfWork uow,
    TimeProvider clock) : IRequestHandler<ClaimNextIngestJobCommand, Result<long?>>
{
    public async Task<Result<long?>> Handle(ClaimNextIngestJobCommand request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var next = await jobs.ListAsync(
            j => j.State == IngestJobState.Pending && (j.NextAttemptAt == null || j.NextAttemptAt <= now),
            j => j.Id, j => j.CreatedAt, skip: 0, take: 1, ct);
        if (next.Count == 0) return Result<long?>.Success(null);

        var job = await jobs.GetByIdAsync(next[0], ct);
        var document = job is null ? null : await documents.GetByIdAsync(job.DocumentId, ct);
        if (job is null || document is null) return Result<long?>.Success(null);

        job.State = IngestJobState.Processing;
        job.StartedAt = now;
        job.Attempts++;
        document.Status = DocumentStatus.Processing;
        jobs.Update(job);
        documents.Update(document);
        await uow.SaveChangesAsync(ct);
        return Result<long?>.Success(job.Id);
    }
}
