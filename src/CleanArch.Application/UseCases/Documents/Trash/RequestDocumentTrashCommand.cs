using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>Đề nghị đưa tài liệu vào thùng rác. Chưa có gì mất đi: tài liệu vẫn dùng bình thường cho tới khi có người duyệt.</summary>
public record RequestDocumentTrashCommand(long DocumentId, string Reason, string RequestedBy) : IRequest<Result<bool>>;

public class RequestDocumentTrashCommandValidator : AbstractValidator<RequestDocumentTrashCommand>
{
    public RequestDocumentTrashCommandValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public class RequestDocumentTrashCommandHandler(IRepository<Document> documents, IUnitOfWork uow, TimeProvider clock)
    : IRequestHandler<RequestDocumentTrashCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RequestDocumentTrashCommand r, CancellationToken ct)
    {
        var document = await documents.GetByIdAsync(r.DocumentId, ct);
        if (document is null) return Result<bool>.Failure(TrashErrors.NotFound);
        if (!document.IsCurrent) return Result<bool>.Failure(TrashErrors.NotCurrent);
        if (document.TrashRequestedAt is not null) return Result<bool>.Failure(TrashErrors.AlreadyRequested);

        document.TrashRequestedBy = r.RequestedBy;
        document.TrashRequestedAt = clock.GetUtcNow().UtcDateTime;
        document.TrashReason = r.Reason.Trim();
        documents.Update(document);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
