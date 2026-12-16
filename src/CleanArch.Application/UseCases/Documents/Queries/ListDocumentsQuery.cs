using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Queries;

/// <summary>Danh sách tài liệu cho màn hình quản trị (FR-UI-004): chỉ phiên bản hiện hành, lọc và phân trang ở database.</summary>
public record ListDocumentsQuery(
    DocumentStatus? Status = null, long? ConnectorId = null, string? Title = null, int Page = 1, int PageSize = 20)
    : IRequest<Result<DocumentPageDto>>;

public class ListDocumentsQueryValidator : AbstractValidator<ListDocumentsQuery>
{
    public ListDocumentsQueryValidator()
    {
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status is not null);
        RuleFor(x => x.Title).MaximumLength(200);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public class ListDocumentsQueryHandler(IRepository<Document> documents) : IRequestHandler<ListDocumentsQuery, Result<DocumentPageDto>>
{
    public async Task<Result<DocumentPageDto>> Handle(ListDocumentsQuery r, CancellationToken ct)
    {
        var title = string.IsNullOrWhiteSpace(r.Title) ? null : r.Title.Trim();
        System.Linq.Expressions.Expression<Func<Document, bool>> filter = d =>
            d.IsCurrent && (r.Status == null || d.Status == r.Status) && (r.ConnectorId == null || d.ConnectorId == r.ConnectorId)
            && (title == null || d.Title.Contains(title));

        var total = await documents.CountAsync(filter, ct);
        var items = await documents.ListAsync(filter,
            d => new DocumentListItemDto(d.Id, d.Title, d.MimeType, d.FileSize, d.Status, d.Version, d.ConnectorId, d.ExternalId, d.CreatedAt,
                d.TrashRequestedBy, d.TrashRequestedAt, d.TrashReason),
            d => d.Id, (r.Page - 1) * r.PageSize, r.PageSize, ct, descending: true);
        return Result<DocumentPageDto>.Success(new DocumentPageDto(r.Page, r.PageSize, total, items));
    }
}
