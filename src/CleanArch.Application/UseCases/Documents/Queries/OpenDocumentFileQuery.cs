using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Queries;

/// <summary>Mở file gốc nếu người gọi có quyền (FR-ACL-008): không có quyền thì từ chối (403), kể cả khi biết id.</summary>
public record OpenDocumentFileQuery(long Id, IReadOnlyCollection<string> Principals, string? UserKey = null, bool IsAdmin = false)
    : IRequest<DocumentFileDto>;

public class OpenDocumentFileQueryHandler(
    IRepository<Document> documents,
    IRepository<DocumentAcl> acls,
    IFileStore files,
    AuditRecorder audit) : IRequestHandler<OpenDocumentFileQuery, DocumentFileDto>
{
    public async Task<DocumentFileDto> Handle(OpenDocumentFileQuery request, CancellationToken ct)
    {
        var doc = await documents.FirstOrDefaultAsync(d => d.Id == request.Id && (d.IsCurrent || request.IsAdmin),
            d => new { d.Id, d.Title, d.FilePath, d.MimeType }, ct);
        if (doc is null) return DocumentFileDto.NotFound;

        var principals = PrincipalNormalizer.NormalizeAll(request.Principals).ToArray();
        var allowed = request.IsAdmin || principals.Length > 0 && await acls.AnyAsync(a => a.DocumentId == doc.Id && principals.Contains(a.Principal), ct);
        if (!allowed)
        {
            await audit.RecordAsync(request.UserKey, AuditActions.FileDenied, null, [], [doc.Id], ct);
            return DocumentFileDto.Forbidden;
        }

        Stream content;
        try { content = await files.OpenReadAsync(doc.FilePath, ct); }
        catch (FileNotFoundException) { return DocumentFileDto.NotFound; }

        await audit.RecordAsync(request.UserKey, AuditActions.FileOpen, null, [], [doc.Id], ct);
        return new DocumentFileDto(DocumentFileOutcome.Ok, content, doc.MimeType, doc.Title + FileTypes.GetExtension(doc.MimeType));
    }
}
