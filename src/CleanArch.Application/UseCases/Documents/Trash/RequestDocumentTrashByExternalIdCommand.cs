using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>
/// Hệ thống khách (qua API key connector) đề nghị xoá tài liệu mà họ đã đẩy lên, theo mã <c>ExternalId</c> của họ. Chỉ là yêu cầu:
/// việc duyệt vẫn do người duyệt trong tenant quyết định, connector không có quyền xoá.
/// </summary>
public record RequestDocumentTrashByExternalIdCommand(long ConnectorId, string ExternalId, string Reason)
    : IRequest<Result<long>>;

public class RequestDocumentTrashByExternalIdCommandValidator : AbstractValidator<RequestDocumentTrashByExternalIdCommand>
{
    public RequestDocumentTrashByExternalIdCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(UploadDocumentCommandValidator.MaxExternalIdLength);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class RequestDocumentTrashByExternalIdCommandHandler(IRepository<Document> documents, ISender sender)
    : IRequestHandler<RequestDocumentTrashByExternalIdCommand, Result<long>>
{
    /// <summary>Người yêu cầu ghi nhận là chính connector, để người duyệt biết yêu cầu đến từ hệ thống nào.</summary>
    public static string RequesterOf(long connectorId) => $"connector:{connectorId}";

    public async Task<Result<long>> Handle(RequestDocumentTrashByExternalIdCommand r, CancellationToken ct)
    {
        var ids = await documents.ListAsync(
            d => d.ConnectorId == r.ConnectorId && d.ExternalId == r.ExternalId && d.IsCurrent,
            d => d.Id, d => d.Id, 0, 1, ct);
        if (ids.Count == 0) return Result<long>.Failure(TrashErrors.NotFound);

        var requested = await sender.Send(new RequestDocumentTrashCommand(ids[0], r.Reason, RequesterOf(r.ConnectorId)), ct);
        return requested.IsSuccess ? Result<long>.Success(ids[0]) : Result<long>.Failure(requested.Error!);
    }
}
