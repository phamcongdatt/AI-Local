using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Queries;

/// <summary>
/// Cây tài liệu theo phòng ban cho người xem: admin thấy tất cả; người khác chỉ thấy phòng ban nằm trong tập principal đã
/// mở rộng của mình (phòng của mình và các phòng con) cùng tài liệu họ có quyền xem. Phòng cha, phòng ngang cấp bị ẩn.
/// </summary>
public record GetDocumentTreeQuery(IReadOnlyCollection<string> Principals, bool IsAdmin) : IRequest<Result<DocumentTreeDto>>;

public class GetDocumentTreeQueryHandler(
    IRepository<Document> documents, IRepository<PrincipalEdge> edges, IRepository<PrincipalNode> nodes)
    : IRequestHandler<GetDocumentTreeQuery, Result<DocumentTreeDto>>
{
    public const int MaxDocuments = 2000;

    private sealed record Row(long Id, string Title, DocumentStatus Status, int Version, List<string> Acl, long ConnectorId, string? ExternalId);

    public async Task<Result<DocumentTreeDto>> Handle(GetDocumentTreeQuery r, CancellationToken ct)
    {
        var principals = r.Principals.ToArray();

        var rows = await documents.ListAsync(
            d => d.IsCurrent && (r.IsAdmin || d.Acls.Any(a => principals.Contains(a.Principal))),
            d => new Row(d.Id, d.Title, d.Status, d.Version, d.Acls.Select(a => a.Principal).ToList(), d.ConnectorId, r.IsAdmin ? d.ExternalId : null),
            d => d.Title, 0, MaxDocuments + 1, ct);
        var truncated = rows.Count > MaxDocuments;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        var allEdges = await edges.ListAsync(null, e => new { e.ChildPrincipal, e.ParentPrincipal }, e => e.Id, 0, ListPrincipalEdgesQueryHandler.MaxRows, ct);
        var names = (await nodes.ListAsync(null, n => new { n.Principal, n.DisplayName }, n => n.Id, 0, ListPrincipalEdgesQueryHandler.MaxRows, ct))
            .ToDictionary(n => n.Principal, n => n.DisplayName);

        // Phòng ban xuất hiện ở cây, danh mục tên hoặc ACL tài liệu; người thường chỉ giữ phần thuộc quyền của mình.
        var depts = allEdges.SelectMany(e => new[] { e.ChildPrincipal, e.ParentPrincipal })
            .Concat(names.Keys).Concat(rows.SelectMany(x => x.Acl))
            .Where(PrincipalHierarchy.IsOrg).ToHashSet();
        var allowed = r.IsAdmin ? depts : depts.Where(d => principals.Contains(d)).ToHashSet();

        // Cha trực tiếp nhìn thấy được; nếu không thì nút là gốc đối với người xem.
        var parentOf = allEdges.Where(e => PrincipalHierarchy.IsOrg(e.ChildPrincipal) && PrincipalHierarchy.IsOrg(e.ParentPrincipal))
            .GroupBy(e => e.ChildPrincipal).ToDictionary(g => g.Key, g => g.Select(e => e.ParentPrincipal).Where(allowed.Contains).FirstOrDefault());

        var treeNodes = allowed.OrderBy(d => d, StringComparer.Ordinal)
            .Select(d => new DocumentTreeNodeDto(d, names.GetValueOrDefault(d) ?? d[(PrincipalHierarchy.OrgKind.Length + 1)..], parentOf.GetValueOrDefault(d)))
            .ToList();

        var items = rows.Select(x => new DocumentTreeItemDto(x.Id, x.Title, x.Status, x.Version, x.Acl.Where(allowed.Contains).Order().ToList(), x.ConnectorId, x.ExternalId)).ToList();
        return Result<DocumentTreeDto>.Success(new DocumentTreeDto(treeNodes, items, truncated));
    }
}
