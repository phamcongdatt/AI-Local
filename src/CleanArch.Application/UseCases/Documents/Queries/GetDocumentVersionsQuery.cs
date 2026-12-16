using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Queries;

public record DocumentVersionDto(long Id, int Version, bool IsCurrent, long FileSize, DateTime CreatedAt);

/// <summary>Các phiên bản của một tài liệu (mới nhất trước), kể cả bản cũ đã không còn được tìm kiếm.</summary>
public record GetDocumentVersionsQuery(long DocumentId) : IRequest<Result<IReadOnlyList<DocumentVersionDto>>>;

public class GetDocumentVersionsQueryHandler(IRepository<Document> documents)
    : IRequestHandler<GetDocumentVersionsQuery, Result<IReadOnlyList<DocumentVersionDto>>>
{
    private const int MaxVersions = 200;

    public async Task<Result<IReadOnlyList<DocumentVersionDto>>> Handle(GetDocumentVersionsQuery r, CancellationToken ct)
    {
        var key = await documents.FirstOrDefaultAsync(d => d.Id == r.DocumentId, d => new { d.ConnectorId, d.ExternalId }, ct);
        if (key is null) return Result<IReadOnlyList<DocumentVersionDto>>.Failure("Không tìm thấy tài liệu.");

        var items = await documents.ListAsync(
            d => key.ExternalId == null ? d.Id == r.DocumentId : d.ConnectorId == key.ConnectorId && d.ExternalId == key.ExternalId,
            d => new DocumentVersionDto(d.Id, d.Version, d.IsCurrent, d.FileSize, d.CreatedAt),
            d => d.Version, 0, MaxVersions, ct, descending: true);
        return Result<IReadOnlyList<DocumentVersionDto>>.Success(items);
    }
}
