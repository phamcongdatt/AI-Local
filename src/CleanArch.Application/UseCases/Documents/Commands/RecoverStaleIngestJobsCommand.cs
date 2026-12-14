using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <summary>Đưa job kẹt ở Processing (worker chết giữa chừng) về Pending, hoặc Failed nếu đã hết lượt thử.</summary>
public record RecoverStaleIngestJobsCommand : IRequest<Result<int>>;

public class RecoverStaleIngestJobsCommandHandler(
    IRepository<IngestJob> jobs,
    IRepository<Document> documents,
    IUnitOfWork uow,
    TimeProvider clock) : IRequestHandler<RecoverStaleIngestJobsCommand, Result<int>>
{
    /// <summary>Giới hạn mỗi lần chạy để không tải quá nhiều; phần còn lại xử lý ở lần khởi động sau.</summary>
    private const int MaxJobsPerRun = 500;

    public async Task<Result<int>> Handle(RecoverStaleIngestJobsCommand request, CancellationToken ct)
    {
        var threshold = clock.GetUtcNow().UtcDateTime - IngestPolicy.StaleAfter;
        var staleIds = await jobs.ListAsync(
            j => j.State == IngestJobState.Processing && j.StartedAt < threshold,
            j => j.Id, j => j.Id, skip: 0, take: MaxJobsPerRun, ct);

        foreach (var id in staleIds)
        {
            // Đọc lại bản có tracking để cập nhật, tránh gắn bản sao rời đã bị tracker giữ.
            var job = await jobs.GetByIdAsync(id, ct);
            if (job is null) continue;

            var exhausted = job.Attempts >= IngestPolicy.MaxAttempts;
            job.State = exhausted ? IngestJobState.Failed : IngestJobState.Pending;
            job.Error = exhausted ? "Xử lý quá thời gian và đã hết lượt thử lại." : job.Error;
            job.StartedAt = null;
            jobs.Update(job);

            var document = await documents.GetByIdAsync(job.DocumentId, ct);
            if (document is not null)
            {
                document.Status = exhausted ? DocumentStatus.Failed : DocumentStatus.Pending;
                documents.Update(document);
            }
        }

        if (staleIds.Count > 0) await uow.SaveChangesAsync(ct);
        return Result<int>.Success(staleIds.Count);
    }
}
