using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Audit.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Audit;

public record ListAuditLogsQuery(string? UserKey = null, string? Action = null, DateTime? From = null, DateTime? To = null,
    int Page = 1, int PageSize = 50) : IRequest<Result<AuditLogPageDto>>;

public class ListAuditLogsQueryValidator : AbstractValidator<ListAuditLogsQuery>
{
    public ListAuditLogsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public class ListAuditLogsQueryHandler(IRepository<AuditLog> logs) : IRequestHandler<ListAuditLogsQuery, Result<AuditLogPageDto>>
{
    public async Task<Result<AuditLogPageDto>> Handle(ListAuditLogsQuery r, CancellationToken ct)
    {
        var user = r.UserKey is null ? null : PrincipalNormalizer.Normalize(r.UserKey);
        System.Linq.Expressions.Expression<Func<AuditLog, bool>> filter = l =>
            (user == null || l.UserKey == user) && (r.Action == null || l.Action == r.Action) &&
            (r.From == null || l.At >= r.From) && (r.To == null || l.At <= r.To);

        var total = await logs.CountAsync(filter, ct);
        var items = await logs.ListAsync(filter,
            l => new AuditLogDto(l.Id, l.At, l.UserKey, l.Action, l.Query, l.ChunkIds, l.DocumentIds),
            l => l.At, (r.Page - 1) * r.PageSize, r.PageSize, ct, descending: true);
        return Result<AuditLogPageDto>.Success(new AuditLogPageDto(r.Page, r.PageSize, total, items));
    }
}
