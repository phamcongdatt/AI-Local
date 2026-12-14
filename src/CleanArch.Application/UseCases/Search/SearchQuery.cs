using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Search.DTOs;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Search;

/// <param name="Principals">Principal của người hỏi (do IPrincipalResolver cấp, không lấy từ client tự khai).</param>
public record SearchQuery(
    string Query,
    IReadOnlyCollection<string> Principals,
    SearchFilter? Filter = null,
    int Page = 1,
    int PageSize = 10,
    string? UserKey = null) : IRequest<Result<SearchResultDto>>;

public class SearchQueryValidator : AbstractValidator<SearchQuery>
{
    public SearchQueryValidator()
    {
        RuleFor(x => x.Query).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
        RuleFor(x => x).Must(x => (long)x.Page * x.PageSize <= SearchPolicy.MaxResultWindow)
            .WithMessage($"Chỉ xem được tối đa {SearchPolicy.MaxResultWindow} kết quả đầu; hãy thu hẹp câu tìm kiếm.");
    }
}

public class SearchQueryHandler(HybridSearchService search, AuditRecorder audit) : IRequestHandler<SearchQuery, Result<SearchResultDto>>
{
    private const int SnippetLength = 300;

    public async Task<Result<SearchResultDto>> Handle(SearchQuery request, CancellationToken ct)
    {
        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);
        var hits = await search.SearchAsync(request.Query, principals, request.Filter ?? SearchFilter.None,
            SearchPolicy.MaxResultWindow, ct);

        var items = hits.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(h => new SearchHitDto(h.ChunkId, h.DocumentId, h.DocumentTitle, h.PageNumber, h.Ordinal,
                h.Text.Length <= SnippetLength ? h.Text : h.Text[..SnippetLength] + "…", h.Score))
            .ToList();

        await audit.RecordAsync(request.UserKey, AuditActions.Search, request.Query,
            items.Select(i => i.ChunkId), items.Select(i => i.DocumentId), ct);

        return Result<SearchResultDto>.Success(new SearchResultDto(request.Page, request.PageSize, hits.Count, items));
    }
}
