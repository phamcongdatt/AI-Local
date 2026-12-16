using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>Thùng rác và các yêu cầu xoá đang chờ duyệt. Chỉ người duyệt được xem.</summary>
public record ListTrashQuery(bool CanApprove) : IRequest<Result<TrashListDto>>;

public class ListTrashQueryHandler(IRepository<Document> documents, IDocumentTrashStore trash)
    : IRequestHandler<ListTrashQuery, Result<TrashListDto>>
{
    private const int MaxRows = 500;

    public async Task<Result<TrashListDto>> Handle(ListTrashQuery r, CancellationToken ct)
    {
        if (!r.CanApprove) return Result<TrashListDto>.Failure(TrashErrors.Forbidden);

        var pending = await documents.ListAsync(d => d.IsCurrent && d.TrashRequestedAt != null,
            d => new TrashItemDto(d.Id, d.Title, d.Version, 1, d.TrashRequestedBy, d.TrashRequestedAt, d.TrashReason, null, null, null),
            d => d.TrashRequestedAt!, 0, MaxRows, ct, descending: true);

        // Mỗi chuỗi phiên bản một dòng, lấy bản mới nhất làm đại diện.
        var trashed = (await trash.FindTrashedAsync(null, ct))
            .GroupBy(d => d.ExternalId is null ? $"#{d.Id}" : $"{d.ConnectorId}/{d.ExternalId}")
            .Select(g => (Head: g.MaxBy(d => d.Version)!, Count: g.Count()))
            .OrderByDescending(x => x.Head.TrashedAt).Take(MaxRows)
            .Select(x => new TrashItemDto(x.Head.Id, x.Head.Title, x.Head.Version, x.Count, x.Head.TrashRequestedBy,
                x.Head.TrashRequestedAt, x.Head.TrashReason, x.Head.TrashedBy, x.Head.TrashedAt, x.Head.PurgeAt))
            .ToList();
        return Result<TrashListDto>.Success(new TrashListDto(pending, trashed));
    }
}
