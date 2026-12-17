using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Folders.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>
/// Chia sẻ (hoặc thu hồi) quyền xem một tài liệu cho người/phòng khác mà không công khai. Chỉ thêm quyền xem, không bớt quyền của ai
/// đã có từ nguồn khác; thu hồi chỉ gỡ phần đã chia sẻ. Chọn tài liệu theo <see cref="DocumentId"/> (quản trị)
/// hoặc <see cref="ConnectorId"/> + <see cref="ExternalId"/> (hệ thống ngoài, chỉ tài liệu của chính connector đó).
/// </summary>
public record ShareDocumentCommand(
    IReadOnlyList<string> Principals, long? DocumentId = null, long? ConnectorId = null, string? ExternalId = null,
    bool Revoke = false, bool ConfirmEveryone = false) : IRequest<Result<ShareResultDto>>;

public class ShareDocumentCommandValidator : AbstractValidator<ShareDocumentCommand>
{
    private const int MaxEntries = 100;

    public ShareDocumentCommandValidator()
    {
        RuleFor(x => x.Principals).NotEmpty();
        RuleFor(x => x.Principals.Count).LessThanOrEqualTo(MaxEntries).When(x => x.Principals is not null);
        RuleForEach(x => x.Principals).Must(PrincipalNormalizer.IsValid)
            .WithMessage("Principal phải có dạng loại:giá-trị (loại là chữ thường, ví dụ user, group, role, dept).");
        RuleFor(x => x.ExternalId).MaximumLength(256);
        RuleFor(x => x).Must(x => x.DocumentId is not null || (x.ConnectorId is not null && !string.IsNullOrWhiteSpace(x.ExternalId)))
            .WithMessage("Cần documentId, hoặc connectorId kèm externalId.");
    }
}

public class ShareDocumentCommandHandler(IRepository<Document> documents, IRepository<DocumentAcl> acls, IUnitOfWork uow)
    : IRequestHandler<ShareDocumentCommand, Result<ShareResultDto>>
{
    public async Task<Result<ShareResultDto>> Handle(ShareDocumentCommand r, CancellationToken ct)
    {
        var principals = PrincipalNormalizer.NormalizeAll(r.Principals);
        if (principals.Count == 0) return Result<ShareResultDto>.Failure("Không có principal hợp lệ.");
        if (!r.Revoke && principals.Contains(WellKnownPrincipals.Everyone) && !r.ConfirmEveryone)
            return Result<ShareResultDto>.Failure(FolderErrors.ConfirmEveryone);

        var id = r.DocumentId is { } documentId
            ? await documents.FirstOrDefaultAsync(d => d.Id == documentId && d.IsCurrent, d => (long?)d.Id, ct)
            : await documents.FirstOrDefaultAsync(d => d.ConnectorId == r.ConnectorId && d.ExternalId == r.ExternalId && d.IsCurrent, d => (long?)d.Id, ct);
        if (id is not { } target) return Result<ShareResultDto>.Failure(FolderErrors.DocumentNotFound);

        int changed;
        if (r.Revoke)
        {
            changed = await acls.DeleteWhereAsync(a => a.DocumentId == target && a.Source == AclSource.Share && principals.Contains(a.Principal), ct);
        }
        else
        {
            var have = (await acls.ListAsync(a => a.DocumentId == target, a => a.Principal, a => a.Id, 0, 10_000, ct)).ToHashSet();
            var add = principals.Where(p => !have.Contains(p))
                .Select(p => new DocumentAcl { DocumentId = target, Principal = p, Source = AclSource.Share }).ToList();
            if (add.Count > 0)
            {
                await acls.AddRangeAsync(add, ct);
                await uow.SaveChangesAsync(ct);
            }
            changed = add.Count;
        }
        return Result<ShareResultDto>.Success(new ShareResultDto(target, changed));
    }
}
