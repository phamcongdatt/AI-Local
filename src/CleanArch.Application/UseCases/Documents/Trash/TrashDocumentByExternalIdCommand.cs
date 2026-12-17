using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>
/// Hệ thống khách (qua API key connector) xoá tài liệu mà họ đã đẩy lên, theo mã <c>ExternalId</c> của họ. Việc ai được bấm xoá do
/// hệ thống khách tự quyết; Vault đưa tài liệu vào thùng rác ngay, giữ <see cref="TrashPolicy.RetentionDays"/> ngày và khôi phục được.
/// Connector không xoá vĩnh viễn được.
/// </summary>
public record TrashDocumentByExternalIdCommand(long ConnectorId, string ExternalId, string Reason)
    : IRequest<Result<long>>;

public class TrashDocumentByExternalIdCommandValidator : AbstractValidator<TrashDocumentByExternalIdCommand>
{
    public TrashDocumentByExternalIdCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(UploadDocumentCommandValidator.MaxExternalIdLength);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class TrashDocumentByExternalIdCommandHandler(IRepository<Document> documents, ISender sender)
    : IRequestHandler<TrashDocumentByExternalIdCommand, Result<long>>
{
    /// <summary>Người xoá ghi nhận là chính connector, để biết thao tác đến từ hệ thống nào.</summary>
    public static string RequesterOf(long connectorId) => $"connector:{connectorId}";

    public async Task<Result<long>> Handle(TrashDocumentByExternalIdCommand r, CancellationToken ct)
    {
        var rows = await documents.ListAsync(
            d => d.ConnectorId == r.ConnectorId && d.ExternalId == r.ExternalId && d.IsCurrent,
            d => new { d.Id, Pending = d.TrashRequestedAt != null }, d => d.Id, 0, 1, ct);
        if (rows.Count == 0) return Result<long>.Failure(TrashErrors.NotFound);
        var id = rows[0].Id;
        var requester = RequesterOf(r.ConnectorId);

        // Đã có yêu cầu chờ duyệt (từ giao diện Vault) thì xoá luôn theo yêu cầu đó.
        if (!rows[0].Pending)
        {
            var requested = await sender.Send(new RequestDocumentTrashCommand(id, r.Reason, requester), ct);
            if (!requested.IsSuccess) return Result<long>.Failure(requested.Error!);
        }

        var decided = await sender.Send(new DecideDocumentTrashCommand(id, Approve: true, requester, CanApprove: true, AllowSelfApproval: true), ct);
        return decided.IsSuccess ? Result<long>.Success(id) : Result<long>.Failure(decided.Error!);
    }
}
