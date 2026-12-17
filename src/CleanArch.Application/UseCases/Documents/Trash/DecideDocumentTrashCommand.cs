using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>
/// Duyệt hoặc từ chối yêu cầu đưa vào thùng rác. Duyệt thì cả chuỗi phiên bản của tài liệu vào thùng rác và được giữ
/// <see cref="TrashPolicy.RetentionDays"/> ngày. Người gửi yêu cầu không tự duyệt được nhưng được rút lại (từ chối).
/// </summary>
/// <remarks><c>AllowSelfApproval</c> chỉ dành cho đường hệ thống bên kia xoá thẳng vào thùng rác (người yêu cầu và người duyệt là một).</remarks>
public record DecideDocumentTrashCommand(long DocumentId, bool Approve, string DeciderKey, bool CanApprove, bool AllowSelfApproval = false)
    : IRequest<Result<bool>>;

public class DecideDocumentTrashCommandHandler(
    IRepository<Document> documents, IRepository<IngestJob> jobs, IUnitOfWork uow, TimeProvider clock)
    : IRequestHandler<DecideDocumentTrashCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(DecideDocumentTrashCommand r, CancellationToken ct)
    {
        var document = await documents.GetByIdAsync(r.DocumentId, ct);
        if (document is null) return Result<bool>.Failure(TrashErrors.NotFound);
        if (document.TrashRequestedAt is null) return Result<bool>.Failure(TrashErrors.NoRequest);

        var isRequester = document.TrashRequestedBy == r.DeciderKey;
        if (!r.CanApprove && !(isRequester && !r.Approve)) return Result<bool>.Failure(TrashErrors.Forbidden);

        if (!r.Approve)
        {
            document.TrashRequestedBy = null;
            document.TrashRequestedAt = null;
            document.TrashReason = null;
            documents.Update(document);
            await uow.SaveChangesAsync(ct);
            return Result<bool>.Success(true);
        }

        if (isRequester && !r.AllowSelfApproval) return Result<bool>.Failure(TrashErrors.SelfApproval);

        var now = clock.GetUtcNow().UtcDateTime;
        var versionIds = document.ExternalId is null
            ? [document.Id]
            : await documents.ListAsync(d => d.ConnectorId == document.ConnectorId && d.ExternalId == document.ExternalId,
                d => d.Id, d => d.Id, 0, 1000, ct);

        await uow.ExecuteInTransactionAsync(async token =>
        {
            foreach (var id in versionIds)
            {
                var version = id == document.Id ? document : await documents.GetByIdAsync(id, token);
                if (version is null) continue;

                // Hạ cờ IsCurrent để ExternalId này tải lên lại được trong lúc tài liệu nằm trong thùng rác.
                version.IsCurrent = false;
                version.TrashedBy = r.DeciderKey;
                version.TrashedAt = now;
                version.PurgeAt = now.AddDays(TrashPolicy.RetentionDays);
                if (version.Status is DocumentStatus.Pending or DocumentStatus.Processing) version.Status = DocumentStatus.Failed;
                documents.Remove(version);
                await CloseOpenJobsAsync(version.Id, token);
            }
            await uow.SaveChangesAsync(token);
        }, ct);

        return Result<bool>.Success(true);
    }

    private async Task CloseOpenJobsAsync(long documentId, CancellationToken ct)
    {
        var ids = await jobs.ListAsync(
            j => j.DocumentId == documentId && (j.State == IngestJobState.Pending || j.State == IngestJobState.Processing),
            j => j.Id, j => j.Id, skip: 0, take: 100, ct);
        foreach (var id in ids)
        {
            var job = await jobs.GetByIdAsync(id, ct);
            if (job is null) continue;
            job.State = IngestJobState.Failed;
            job.Error = "Tài liệu đã vào thùng rác.";
            jobs.Update(job);
        }
    }
}
