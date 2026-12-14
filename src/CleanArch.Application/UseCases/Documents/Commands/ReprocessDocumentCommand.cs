using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <summary>Xử lý lại tài liệu đang ở trạng thái Lỗi: đặt lại Pending và tạo job mới cho worker.</summary>
public record ReprocessDocumentCommand(long DocumentId) : IRequest<Result<bool>>;

public class ReprocessDocumentCommandHandler(
    IRepository<Document> documents,
    IRepository<IngestJob> jobs,
    IUnitOfWork uow,
    IIngestSignal signal) : IRequestHandler<ReprocessDocumentCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(ReprocessDocumentCommand request, CancellationToken ct)
    {
        var document = await documents.GetByIdAsync(request.DocumentId, ct);
        if (document is null) return Result<bool>.Failure(DeleteDocumentCommandHandler.NotFound);
        if (!document.IsCurrent) return Result<bool>.Failure("Chỉ xử lý lại phiên bản đang hiệu lực của tài liệu.");
        if (document.Status != DocumentStatus.Failed) return Result<bool>.Failure("Chỉ xử lý lại được tài liệu đang ở trạng thái Lỗi.");

        document.Status = DocumentStatus.Pending;
        documents.Update(document);
        await jobs.AddAsync(new IngestJob { DocumentId = document.Id }, ct);
        await uow.SaveChangesAsync(ct);
        signal.Notify();
        return Result<bool>.Success(true);
    }
}
