using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <summary>Thay toàn bộ cây phân quyền của tenant hiện hành (rỗng = xoá cây).</summary>
public record ReplacePrincipalEdgesCommand(IReadOnlyList<PrincipalEdgeDto> Edges) : IRequest<Result<IReadOnlyList<PrincipalEdgeDto>>>;

public class ReplacePrincipalEdgesCommandValidator : AbstractValidator<ReplacePrincipalEdgesCommand>
{
    public ReplacePrincipalEdgesCommandValidator()
    {
        RuleFor(x => x.Edges).NotNull();
        RuleFor(x => x.Edges.Count).LessThanOrEqualTo(ListPrincipalEdgesQueryHandler.MaxRows).When(x => x.Edges is not null);
        RuleForEach(x => x.Edges).ChildRules(e =>
        {
            e.RuleFor(x => x.Child).Must(PrincipalNormalizer.IsValid).WithMessage("Principal con phải có dạng loại:giá-trị.");
            e.RuleFor(x => x.Parent).Must(PrincipalNormalizer.IsValid).WithMessage("Principal cha phải có dạng loại:giá-trị.");
        });
    }
}

public class ReplacePrincipalEdgesCommandHandler(IRepository<PrincipalEdge> edges, IUnitOfWork uow)
    : IRequestHandler<ReplacePrincipalEdgesCommand, Result<IReadOnlyList<PrincipalEdgeDto>>>
{
    public async Task<Result<IReadOnlyList<PrincipalEdgeDto>>> Handle(ReplacePrincipalEdgesCommand request, CancellationToken ct)
    {
        var normalized = request.Edges
            .Select(e => (Child: PrincipalNormalizer.Normalize(e.Child), Parent: PrincipalNormalizer.Normalize(e.Parent)))
            .Distinct().ToList();

        if (normalized.Any(e => e.Child == e.Parent))
            return Result<IReadOnlyList<PrincipalEdgeDto>>.Failure("Một principal không thể là cha của chính nó.");
        if (PrincipalHierarchy.HasCycle(normalized))
            return Result<IReadOnlyList<PrincipalEdgeDto>>.Failure("Cây phân quyền có vòng lặp (A là cha của B và B lại là cha của A).");

        await uow.ExecuteInTransactionAsync(async token =>
        {
            await edges.DeleteWhereAsync(_ => true, token);
            await edges.AddRangeAsync(normalized.Select(e => new PrincipalEdge { ChildPrincipal = e.Child, ParentPrincipal = e.Parent }), token);
            await uow.SaveChangesAsync(token);
        }, ct);

        IReadOnlyList<PrincipalEdgeDto> result = normalized.OrderBy(e => e.Child).ThenBy(e => e.Parent)
            .Select(e => new PrincipalEdgeDto(e.Child, e.Parent)).ToList();
        return Result<IReadOnlyList<PrincipalEdgeDto>>.Success(result);
    }
}
