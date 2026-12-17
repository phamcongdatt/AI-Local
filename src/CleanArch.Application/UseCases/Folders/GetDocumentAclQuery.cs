using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Folders.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>Ai đang được xem tài liệu và vì lý do nào (thủ công, connector, chia sẻ, kế thừa từ thư mục). Dành cho quản trị.</summary>
public record GetDocumentAclQuery(long DocumentId) : IRequest<Result<IReadOnlyList<DocumentAclEntryDto>>>;

public class GetDocumentAclQueryHandler(IRepository<Document> documents, IRepository<DocumentAcl> acls)
    : IRequestHandler<GetDocumentAclQuery, Result<IReadOnlyList<DocumentAclEntryDto>>>
{
    public async Task<Result<IReadOnlyList<DocumentAclEntryDto>>> Handle(GetDocumentAclQuery r, CancellationToken ct)
    {
        if (!await documents.AnyAsync(d => d.Id == r.DocumentId, ct))
            return Result<IReadOnlyList<DocumentAclEntryDto>>.Failure(FolderErrors.DocumentNotFound);

        var rows = await acls.ListAsync(a => a.DocumentId == r.DocumentId, a => new DocumentAclEntryDto(a.Principal, a.Source),
            a => a.Principal, 0, 1000, ct);
        return Result<IReadOnlyList<DocumentAclEntryDto>>.Success(rows);
    }
}
