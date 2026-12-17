using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>Chuyển tài liệu (cả chuỗi phiên bản) sang thư mục khác; quyền kế thừa đổi theo. <c>null</c> = bỏ về "chưa phân loại".</summary>
public record MoveDocumentCommand(long DocumentId, long? FolderId) : IRequest<Result<bool>>;

public class MoveDocumentCommandHandler(IRepository<Document> documents, IRepository<Folder> folders, IUnitOfWork uow, FolderService service)
    : IRequestHandler<MoveDocumentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(MoveDocumentCommand r, CancellationToken ct)
    {
        var doc = await documents.FirstOrDefaultAsync(d => d.Id == r.DocumentId, d => new { d.Id, d.TenantId, d.ConnectorId, d.ExternalId, d.IsCurrent }, ct);
        if (doc is null) return Result<bool>.Failure(FolderErrors.DocumentNotFound);
        if (r.FolderId is { } folderId && !await folders.AnyAsync(f => f.Id == folderId && f.TenantId == doc.TenantId, ct))
            return Result<bool>.Failure(FolderErrors.NotFound);

        var chain = doc.ExternalId is null
            ? [doc.Id]
            : await documents.ListAsync(d => d.ConnectorId == doc.ConnectorId && d.ExternalId == doc.ExternalId,
                d => d.Id, d => d.Id, 0, 1000, ct);
        foreach (var id in chain)
        {
            var version = await documents.GetByIdAsync(id, ct);
            if (version is null) continue;
            version.FolderId = r.FolderId;
            documents.Update(version);
        }
        await uow.SaveChangesAsync(ct);

        var current = doc.IsCurrent
            ? doc.Id
            : await documents.FirstOrDefaultAsync(d => d.ConnectorId == doc.ConnectorId && d.ExternalId == doc.ExternalId && d.IsCurrent, d => (long?)d.Id, ct);
        if (current is { } currentId) await service.RefreshDocumentsAsync(doc.TenantId, [currentId], ct);
        return Result<bool>.Success(true);
    }
}
