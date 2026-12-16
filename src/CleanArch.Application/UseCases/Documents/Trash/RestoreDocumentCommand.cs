using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>Khôi phục cả chuỗi phiên bản từ thùng rác; bản mới nhất lại là bản hiện hành. Chỉ người duyệt được làm.</summary>
public record RestoreDocumentCommand(long DocumentId, bool CanApprove) : IRequest<Result<bool>>;

public class RestoreDocumentCommandHandler(IDocumentTrashStore trash, IRepository<Document> documents, IUnitOfWork uow)
    : IRequestHandler<RestoreDocumentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RestoreDocumentCommand r, CancellationToken ct)
    {
        if (!r.CanApprove) return Result<bool>.Failure(TrashErrors.Forbidden);

        var document = (await trash.FindTrashedAsync(d => d.Id == r.DocumentId, ct)).FirstOrDefault();
        if (document is null) return Result<bool>.Failure(TrashErrors.NotFound);

        var versions = document.ExternalId is null
            ? [document]
            : await trash.FindTrashedAsync(d => d.ConnectorId == document.ConnectorId && d.ExternalId == document.ExternalId, ct);

        // Trong lúc ở thùng rác đã có người tải lên tài liệu cùng tên: khôi phục sẽ có hai bản hiện hành cho một tên.
        if (document.ExternalId is not null && await documents.AnyAsync(
                d => d.ConnectorId == document.ConnectorId && d.ExternalId == document.ExternalId && d.IsCurrent, ct))
            return Result<bool>.Failure(TrashErrors.NameTaken);

        var latest = versions.MaxBy(v => v.Version)!;
        foreach (var v in versions)
        {
            v.IsDeleted = false;
            v.TrashedBy = null;
            v.TrashedAt = null;
            v.PurgeAt = null;
            v.TrashRequestedBy = null;
            v.TrashRequestedAt = null;
            v.TrashReason = null;
            v.LastModifiedAt = DateTime.UtcNow;
            v.IsCurrent = v == latest;
        }
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
