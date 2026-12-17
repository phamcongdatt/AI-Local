using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Queries;

public record GetDocumentByIdQuery(long Id) : IRequest<Result<DocumentDto>>;

public class GetDocumentByIdQueryHandler(
    IRepository<Document> documents,
    IRepository<DocumentChunk> chunks,
    IRepository<IngestJob> jobs) : IRequestHandler<GetDocumentByIdQuery, Result<DocumentDto>>
{
    public async Task<Result<DocumentDto>> Handle(GetDocumentByIdQuery request, CancellationToken ct)
    {
        var doc = await documents.FirstOrDefaultAsync(d => d.Id == request.Id,
            d => new { d.Id, d.Title, d.MimeType, d.FileSize, d.Status, d.Version, d.IsCurrent, d.ConnectorId, d.ExternalId }, ct);
        if (doc is null) return Result<DocumentDto>.Failure("Không tìm thấy tài liệu.");

        var chunkCount = await chunks.CountAsync(c => c.DocumentId == request.Id, ct);
        var lowConfidence = await chunks.CountAsync(
            c => c.DocumentId == request.Id && c.OcrConfidence < IngestPolicy.LowOcrConfidence, ct);
        var lastJob = await jobs.ListAsync(j => j.DocumentId == request.Id, j => j.Error, j => j.Id, 0, 1, ct, descending: true); // job mới nhất

        return Result<DocumentDto>.Success(new DocumentDto(
            doc.Id, doc.Title, doc.MimeType, doc.FileSize, doc.Status, doc.Version, doc.IsCurrent, chunkCount, lowConfidence, lastJob.FirstOrDefault(), doc.ConnectorId, doc.ExternalId));
    }
}
