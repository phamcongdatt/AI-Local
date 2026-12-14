using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <summary>
/// Đồng bộ ACL do connector dịch từ nguồn (KV-035, BR-ACL-06): chỉ ghi đè các dòng <c>Source=Connector</c>, giữ nguyên
/// phần <c>Manual</c>. Principal bị thu hồi ở nguồn sẽ mất hiệu lực ngay sau lần đồng bộ này (T08).
/// Phần lên lịch gọi lệnh này thuộc connector (GĐ4).
/// </summary>
public record SyncConnectorAclCommand(long DocumentId, IReadOnlyList<string> SourcePrincipals) : IRequest<Result<AclSyncResultDto>>;

public class SyncConnectorAclCommandHandler(
    IRepository<Document> documents,
    IRepository<DocumentAcl> acls,
    IUnitOfWork uow,
    AuditRecorder audit) : IRequestHandler<SyncConnectorAclCommand, Result<AclSyncResultDto>>
{
    public const string SystemUser = "system";

    public async Task<Result<AclSyncResultDto>> Handle(SyncConnectorAclCommand request, CancellationToken ct)
    {
        if (!await documents.AnyAsync(d => d.Id == request.DocumentId, ct))
            return Result<AclSyncResultDto>.Failure("Không tìm thấy tài liệu.");

        var wanted = PrincipalNormalizer.NormalizeAll(request.SourcePrincipals);
        var existing = await acls.ListAsync(a => a.DocumentId == request.DocumentId,
            a => new { a.Principal, a.Source }, a => a.Id, 0, 10_000, ct);

        var currentFromConnector = existing.Where(a => a.Source == AclSource.Connector).Select(a => a.Principal).ToHashSet();
        var anySource = existing.Select(a => a.Principal).ToHashSet();

        var toRemove = currentFromConnector.Except(wanted).ToArray();
        // Principal đã có ở dạng Manual thì không thêm bản Connector (trùng unique index).
        var toAdd = wanted.Where(p => !anySource.Contains(p)).ToList();

        if (toRemove.Length > 0 || toAdd.Count > 0)
        {
            await uow.ExecuteInTransactionAsync(async token =>
            {
                if (toRemove.Length > 0)
                    await acls.DeleteWhereAsync(a => a.DocumentId == request.DocumentId
                        && a.Source == AclSource.Connector && toRemove.Contains(a.Principal), token);
                await acls.AddRangeAsync(toAdd.Select(p => new DocumentAcl
                    { DocumentId = request.DocumentId, Principal = p, Source = AclSource.Connector }), token);
                await uow.SaveChangesAsync(token);
            }, ct);

            await audit.RecordAsync(SystemUser, AuditActions.AclSync, $"+{toAdd.Count} -{toRemove.Length}", [], [request.DocumentId], ct);
        }

        return Result<AclSyncResultDto>.Success(new AclSyncResultDto(toAdd.Count, toRemove.Length));
    }
}
