using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Folders.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>
/// Cây Kho → Thư mục → Tài liệu cho người xem. Admin thấy tất cả. Người thường thấy tài liệu họ có quyền xem cùng các thư mục chứa chúng
/// (kể cả thư mục cha, để hiển thị đường dẫn) và các thư mục được cấp quyền trực tiếp cho họ.
/// </summary>
public record GetLibraryTreeQuery(IReadOnlyCollection<string> Principals, bool IsAdmin) : IRequest<Result<LibraryTreeDto>>;

public class GetLibraryTreeQueryHandler(IRepository<Folder> folders, IRepository<FolderAcl> folderAcls, IRepository<Document> documents)
    : IRequestHandler<GetLibraryTreeQuery, Result<LibraryTreeDto>>
{
    public const int MaxDocuments = 2000;

    public async Task<Result<LibraryTreeDto>> Handle(GetLibraryTreeQuery r, CancellationToken ct)
    {
        var principals = r.Principals.ToArray();

        var rows = await documents.ListAsync(
            d => d.IsCurrent && (r.IsAdmin || d.Acls.Any(a => principals.Contains(a.Principal))),
            d => new LibraryDocumentDto(d.Id, d.Title, d.Status, d.Version, d.FolderId, d.ConnectorId, r.IsAdmin ? d.ExternalId : null),
            d => d.Title, 0, MaxDocuments + 1, ct);
        var truncated = rows.Count > MaxDocuments;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        var all = await folders.ListAsync(null, f => new { f.Id, f.ParentId, f.Name, f.Kind }, f => f.Name, 0, FolderService.MaxFolders, ct);
        var acl = (await folderAcls.ListAsync(null, a => new { a.FolderId, a.Principal }, a => a.Id, 0, FolderService.MaxFolders * 100, ct))
            .ToLookup(a => a.FolderId, a => a.Principal);

        var visible = new HashSet<long>();
        if (r.IsAdmin)
            visible.UnionWith(all.Select(f => f.Id));
        else
        {
            var parentOf = all.ToDictionary(f => f.Id, f => f.ParentId);
            var seeds = rows.Where(d => d.FolderId is not null).Select(d => d.FolderId!.Value)
                .Concat(all.Where(f => acl[f.Id].Any(p => principals.Contains(p))).Select(f => f.Id));
            foreach (var seed in seeds)
            {
                // Đi ngược lên tới gốc; dừng khi gặp thư mục đã được thêm (phần trên của nó cũng đã được thêm).
                var cursor = (long?)seed;
                while (cursor is { } id && parentOf.ContainsKey(id) && visible.Add(id)) cursor = parentOf[id];
            }
        }

        var dtos = all.Where(f => visible.Contains(f.Id))
            .Select(f => new LibraryFolderDto(f.Id, f.ParentId, f.Name, f.Kind, r.IsAdmin ? acl[f.Id].Order().ToList() : [])).ToList();
        return Result<LibraryTreeDto>.Success(new LibraryTreeDto(dtos, rows, truncated));
    }
}
