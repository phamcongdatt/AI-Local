using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>
/// Thư mục và quyền kế thừa. Quyền xem của kho/thư mục được ghi sẵn xuống ACL của từng tài liệu bên dưới (nguồn <see cref="AclSource.Folder"/>)
/// nên tìm kiếm và hỏi đáp vẫn chỉ lọc theo <c>DocumentAcl</c> như trước. Quyền thủ công, chia sẻ và quyền từ connector không bị đụng tới.
/// </summary>
public class FolderService(
    IRepository<Folder> folders,
    IRepository<FolderAcl> folderAcls,
    IRepository<Document> documents,
    IRepository<DocumentAcl> acls,
    IUnitOfWork uow)
{
    public const int MaxFolders = 5000;
    private const int MaxDocumentsPerRefresh = 100_000;
    private const int BatchSize = 200;
    private const int MaxAclRowsPerBatch = 100_000;

    private sealed record Node(long Id, long? ParentId, string Name);

    private Task<List<Node>> LoadNodesAsync(long tenantId, CancellationToken ct) =>
        folders.ListAsync(f => f.TenantId == tenantId, f => new Node(f.Id, f.ParentId, f.Name), f => f.Id, 0, MaxFolders, ct);

    /// <summary>Tìm hoặc tạo chuỗi kho/thư mục theo đường dẫn, trả về id thư mục cuối.</summary>
    public async Task<Result<long>> EnsurePathAsync(long tenantId, IReadOnlyList<string> segments, CancellationToken ct)
    {
        var nodes = await LoadNodesAsync(tenantId, ct);
        long? parent = null;
        foreach (var name in segments)
        {
            var match = nodes.FirstOrDefault(n => n.ParentId == parent && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                if (nodes.Count >= MaxFolders) return Result<long>.Failure(FolderErrors.TooMany);
                var created = new Folder { TenantId = tenantId, ParentId = parent, Name = name };
                await folders.AddAsync(created, ct);
                await uow.SaveChangesAsync(ct);
                match = new Node(created.Id, parent, name);
                nodes.Add(match);
            }
            parent = match.Id;
        }
        return parent is { } id ? Result<long>.Success(id) : Result<long>.Failure(FolderErrors.InvalidName);
    }

    /// <summary>Đặt lại toàn bộ quyền của một thư mục rồi tính lại quyền kế thừa cho mọi tài liệu bên dưới.</summary>
    public Task SetAclAsync(long tenantId, long folderId, IReadOnlyList<string> principals, CancellationToken ct) =>
        uow.ExecuteInTransactionAsync(async token =>
        {
            await folderAcls.DeleteWhereAsync(a => a.FolderId == folderId, token);
            await folderAcls.AddRangeAsync(principals.Select(p => new FolderAcl { FolderId = folderId, TenantId = tenantId, Principal = p }), token);
            await uow.SaveChangesAsync(token);
            await RefreshFolderAsync(tenantId, folderId, token);
        }, ct);

    /// <summary>Tính lại quyền kế thừa cho mọi tài liệu hiện hành trong thư mục và các thư mục con.</summary>
    public async Task RefreshFolderAsync(long tenantId, long folderId, CancellationToken ct)
    {
        var nodes = await LoadNodesAsync(tenantId, ct);
        var children = nodes.ToLookup(n => n.ParentId);
        var subtree = new HashSet<long> { folderId };
        var queue = new Queue<long>([folderId]);
        while (queue.Count > 0)
            foreach (var child in children[queue.Dequeue()])
                if (subtree.Add(child.Id)) queue.Enqueue(child.Id);

        var ids = await documents.ListAsync(d => d.FolderId != null && subtree.Contains(d.FolderId.Value) && d.IsCurrent,
            d => d.Id, d => d.Id, 0, MaxDocumentsPerRefresh, ct);
        await RefreshDocumentsAsync(tenantId, ids, ct);
    }

    /// <summary>Tính lại phần quyền kế thừa (nguồn Folder) cho các tài liệu: bỏ dòng không còn lý do tồn tại, thêm dòng còn thiếu.</summary>
    public async Task RefreshDocumentsAsync(long tenantId, IReadOnlyList<long> documentIds, CancellationToken ct)
    {
        if (documentIds.Count == 0) return;
        var nodes = await LoadNodesAsync(tenantId, ct);
        var parentOf = nodes.ToDictionary(n => n.Id, n => n.ParentId);
        var own = (await folderAcls.ListAsync(a => a.TenantId == tenantId, a => new { a.FolderId, a.Principal }, a => a.Id, 0, MaxFolders * 100, ct))
            .ToLookup(a => a.FolderId, a => a.Principal);

        HashSet<string> Effective(long? folderId)
        {
            var result = new HashSet<string>();
            for (var depth = 0; folderId is { } id && depth <= FolderPath.MaxDepth * 2; depth++)
            {
                result.UnionWith(own[id]);
                folderId = parentOf.GetValueOrDefault(id);
            }
            return result;
        }

        foreach (var batch in documentIds.Chunk(BatchSize))
        {
            var ids = batch.ToList();
            var docs = await documents.ListAsync(d => ids.Contains(d.Id), d => new { d.Id, d.FolderId }, d => d.Id, 0, BatchSize, ct);
            var existing = (await acls.ListAsync(a => ids.Contains(a.DocumentId), a => new { a.Id, a.DocumentId, a.Principal, a.Source },
                a => a.Id, 0, MaxAclRowsPerBatch, ct)).ToLookup(a => a.DocumentId);

            var remove = new List<long>();
            var add = new List<DocumentAcl>();
            foreach (var doc in docs)
            {
                var wanted = Effective(doc.FolderId);
                var rows = existing[doc.Id].ToList();
                remove.AddRange(rows.Where(r => r.Source == AclSource.Folder && !wanted.Contains(r.Principal)).Select(r => r.Id));
                var have = rows.Select(r => r.Principal).ToHashSet();
                add.AddRange(wanted.Where(p => !have.Contains(p))
                    .Select(p => new DocumentAcl { DocumentId = doc.Id, Principal = p, Source = AclSource.Folder }));
            }

            if (remove.Count > 0) await acls.DeleteWhereAsync(a => remove.Contains(a.Id), ct);
            if (add.Count > 0) await acls.AddRangeAsync(add, ct);
            if (add.Count > 0) await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>Phiên bản mới của tài liệu giữ các quyền đã được chia sẻ.</summary>
    public async Task CarryOverSharesAsync(long previousDocumentId, long newDocumentId, CancellationToken ct)
    {
        var shared = await acls.ListAsync(a => a.DocumentId == previousDocumentId && a.Source == AclSource.Share,
            a => a.Principal, a => a.Id, 0, 10_000, ct);
        if (shared.Count == 0) return;

        var have = (await acls.ListAsync(a => a.DocumentId == newDocumentId, a => a.Principal, a => a.Id, 0, 10_000, ct)).ToHashSet();
        var add = shared.Where(p => !have.Contains(p))
            .Select(p => new DocumentAcl { DocumentId = newDocumentId, Principal = p, Source = AclSource.Share }).ToList();
        if (add.Count == 0) return;
        await acls.AddRangeAsync(add, ct);
        await uow.SaveChangesAsync(ct);
    }
}
