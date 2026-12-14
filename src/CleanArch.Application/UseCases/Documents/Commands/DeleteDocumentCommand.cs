using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <summary>
/// Xoá mềm tài liệu (FR-ING-006): tài liệu biến khỏi danh sách, tìm kiếm và hỏi đáp ngay lập tức.
/// Đoạn trích (dữ liệu dẫn xuất) bị xoá cứng; file gốc và ACL được giữ để truy vết.
/// </summary>
public record DeleteDocumentCommand(long DocumentId) : IRequest<Result<bool>>;

public class DeleteDocumentCommandHandler(
    IRepository<Document> documents,
    IRepository<DocumentChunk> chunks,
    IRepository<IngestJob> jobs,
    IUnitOfWork uow) : IRequestHandler<DeleteDocumentCommand, Result<bool>>
{
    public const string NotFound = "Không tìm thấy tài liệu.";

    public async Task<Result<bool>> Handle(DeleteDocumentCommand request, CancellationToken ct)
    {
        var document = await documents.GetByIdAsync(request.DocumentId, ct);
        if (document is null) return Result<bool>.Failure(NotFound);

        await uow.ExecuteInTransactionAsync(async token =>
        {
            // Bỏ cờ IsCurrent để ExternalId này nạp lại được (chỉ bản IsCurrent bị ràng buộc duy nhất).
            document.IsCurrent = false;
            documents.Remove(document);
            await CloseOpenJobsAsync(document.Id, token);
            await uow.SaveChangesAsync(token);
            await chunks.DeleteWhereAsync(c => c.DocumentId == document.Id, token);
        }, ct);

        return Result<bool>.Success(true);
    }

    /// <summary>Job chờ hoặc đang chạy của tài liệu đã xoá không còn ý nghĩa nên đóng lại.</summary>
    private async Task CloseOpenJobsAsync(long documentId, CancellationToken ct)
    {
        var ids = await jobs.ListAsync(
            j => j.DocumentId == documentId && (j.State == IngestJobState.Pending || j.State == IngestJobState.Processing),
            j => j.Id, j => j.Id, skip: 0, take: 100, ct);
        foreach (var id in ids)
        {
            var job = await jobs.GetByIdAsync(id, ct);
            if (job is null) continue;
            job.State = IngestJobState.Failed;
            job.Error = "Tài liệu đã bị xoá.";
            jobs.Update(job);
        }
    }
}
