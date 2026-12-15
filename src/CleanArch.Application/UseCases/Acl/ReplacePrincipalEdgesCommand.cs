using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <summary>
/// Thay toàn bộ cây phân quyền của tenant hiện hành (rỗng = xoá cây). <paramref name="Nodes"/> là tên hiển thị
/// các principal: null = giữ nguyên danh mục cũ, danh sách (kể cả rỗng) = thay toàn bộ danh mục.
/// </summary>
public record ReplacePrincipalEdgesCommand(IReadOnlyList<PrincipalEdgeDto> Edges, IReadOnlyList<PrincipalNodeDto>? Nodes = null)
    : IRequest<Result<IReadOnlyList<PrincipalEdgeDto>>>;

public class ReplacePrincipalEdgesCommandValidator : AbstractValidator<ReplacePrincipalEdgesCommand>
{
    public const int MaxNameLength = 200;

    public ReplacePrincipalEdgesCommandValidator()
    {
        RuleFor(x => x.Nodes!.Count).LessThanOrEqualTo(ListPrincipalEdgesQueryHandler.MaxRows).When(x => x.Nodes is not null);
        RuleForEach(x => x.Nodes).ChildRules(n =>
        {
            n.RuleFor(x => x.Principal).Must(PrincipalNormalizer.IsValid).WithMessage("Principal của mục tên phải có dạng loại:giá-trị.");
            n.RuleFor(x => x.Name).NotEmpty().MaximumLength(MaxNameLength).WithMessage($"Tên hiển thị không được rỗng và tối đa {MaxNameLength} ký tự.");
        }).When(x => x.Nodes is not null);

        RuleFor(x => x.Edges).NotNull();
        RuleFor(x => x.Edges.Count).LessThanOrEqualTo(ListPrincipalEdgesQueryHandler.MaxRows).When(x => x.Edges is not null);
        RuleForEach(x => x.Edges).ChildRules(e =>
        {
            e.RuleFor(x => x.Child).Must(PrincipalNormalizer.IsValid).WithMessage("Principal con phải có dạng loại:giá-trị.");
            e.RuleFor(x => x.Parent).Must(PrincipalNormalizer.IsValid).WithMessage("Principal cha phải có dạng loại:giá-trị.");
        });
    }
}

public class ReplacePrincipalEdgesCommandHandler(IRepository<PrincipalEdge> edges, IRepository<PrincipalNode> nodes, IUnitOfWork uow)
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

        // Trùng principal thì lấy tên cuối cùng.
        var names = request.Nodes?
            .GroupBy(n => PrincipalNormalizer.Normalize(n.Principal))
            .Select(g => new PrincipalNode { Principal = g.Key, DisplayName = g.Last().Name.Trim() })
            .ToList();

        await uow.ExecuteInTransactionAsync(async token =>
        {
            await edges.DeleteWhereAsync(_ => true, token);
            await edges.AddRangeAsync(normalized.Select(e => new PrincipalEdge { ChildPrincipal = e.Child, ParentPrincipal = e.Parent }), token);
            if (names is not null)
            {
                await nodes.DeleteWhereAsync(_ => true, token);
                await nodes.AddRangeAsync(names, token);
            }
            await uow.SaveChangesAsync(token);
        }, ct);

        IReadOnlyList<PrincipalEdgeDto> result = normalized.OrderBy(e => e.Child).ThenBy(e => e.Parent)
            .Select(e => new PrincipalEdgeDto(e.Child, e.Parent)).ToList();
        return Result<IReadOnlyList<PrincipalEdgeDto>>.Success(result);
    }
}
