using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <summary>
/// Đặt lại toàn bộ quyền xem của một thư mục (kéo theo thư mục con và tài liệu bên dưới).
/// Chọn thư mục theo <see cref="FolderId"/>, hoặc theo <see cref="ConnectorId"/> + <see cref="Path"/> (tự tạo đường dẫn còn thiếu) khi hệ thống ngoài gọi.
/// </summary>
public record SetFolderAclCommand(
    IReadOnlyList<string> Principals, long? FolderId = null, long? ConnectorId = null, string? Path = null,
    bool ConfirmEveryone = false) : IRequest<Result<long>>;

public class SetFolderAclCommandValidator : AbstractValidator<SetFolderAclCommand>
{
    private const int MaxEntries = 100;

    public SetFolderAclCommandValidator()
    {
        RuleFor(x => x.Principals).NotNull();
        RuleFor(x => x.Principals.Count).LessThanOrEqualTo(MaxEntries).When(x => x.Principals is not null);
        RuleForEach(x => x.Principals).Must(PrincipalNormalizer.IsValid)
            .WithMessage("Principal phải có dạng loại:giá-trị (loại là chữ thường, ví dụ user, group, role, dept).");
        RuleFor(x => x).Must(x => x.FolderId is not null || (x.ConnectorId is not null && !string.IsNullOrWhiteSpace(x.Path)))
            .WithMessage("Cần folderId, hoặc connectorId kèm path.");
    }
}

public class SetFolderAclCommandHandler(IRepository<Folder> folders, IRepository<Connector> connectors, FolderService service)
    : IRequestHandler<SetFolderAclCommand, Result<long>>
{
    public async Task<Result<long>> Handle(SetFolderAclCommand r, CancellationToken ct)
    {
        var principals = PrincipalNormalizer.NormalizeAll(r.Principals);
        if (principals.Contains(WellKnownPrincipals.Everyone) && !r.ConfirmEveryone)
            return Result<long>.Failure(FolderErrors.ConfirmEveryone);

        long tenantId, folderId;
        if (r.FolderId is { } id)
        {
            var folder = await folders.FirstOrDefaultAsync(f => f.Id == id, f => new { f.Id, f.TenantId }, ct);
            if (folder is null) return Result<long>.Failure(FolderErrors.NotFound);
            (tenantId, folderId) = (folder.TenantId, folder.Id);
        }
        else
        {
            if (!FolderPath.TryParse(r.Path, out var segments, out var error)) return Result<long>.Failure(error!);
            if (segments.Count == 0) return Result<long>.Failure(FolderErrors.InvalidName);
            var connector = await connectors.FirstOrDefaultAsync(c => c.Id == r.ConnectorId && c.IsEnabled, c => new { c.TenantId }, ct);
            if (connector is null) return Result<long>.Failure(FolderErrors.UnknownConnector);

            var ensured = await service.EnsurePathAsync(connector.TenantId, segments, ct);
            if (!ensured.IsSuccess) return ensured;
            (tenantId, folderId) = (connector.TenantId, ensured.Value);
        }

        await service.SetAclAsync(tenantId, folderId, principals, ct);
        return Result<long>.Success(folderId);
    }
}
