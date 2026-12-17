using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Application.UseCases.Folders;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Documents.Commands;

/// <param name="Content">Nội dung file; handler đọc hết rồi không giữ stream.</param>
/// <param name="ConnectorId">null = connector Manual của tenant hiện hành.</param>
/// <param name="Path">Kho/thư mục chứa tài liệu, dạng <c>Kho/Thư mục/Thư mục con</c>; tự tạo phần còn thiếu. null = giữ nguyên vị trí (tài liệu mới thì chưa phân loại).</param>
public record UploadDocumentCommand(
    string FileName,
    Stream Content,
    string? Title = null,
    long? ConnectorId = null,
    string? ExternalId = null,
    IReadOnlyList<string>? Acl = null,
    string? Path = null) : IRequest<Result<UploadDocumentResultDto>>;

public class UploadDocumentCommandValidator : AbstractValidator<UploadDocumentCommand>
{
    private const int MaxAclEntries = 100;
    internal const int MaxExternalIdLength = 256;

    public UploadDocumentCommandValidator()
    {
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260)
            .Must(name => FileTypes.GetMimeType(name) is not null)
            .WithMessage($"Loại file không được hỗ trợ. Hỗ trợ: {string.Join(", ", FileTypes.SupportedExtensions)}.");
        RuleFor(x => x.Content).NotNull();
        RuleFor(x => x.Title).MaximumLength(500);
        RuleFor(x => x.ExternalId).MaximumLength(MaxExternalIdLength);
        RuleFor(x => x.Path).Custom((path, context) =>
        {
            if (!FolderPath.TryParse(path, out _, out var error)) context.AddFailure(nameof(UploadDocumentCommand.Path), error!);
        });
        RuleFor(x => x.Acl!.Count).LessThanOrEqualTo(MaxAclEntries).When(x => x.Acl is not null);
        RuleForEach(x => x.Acl).Must(PrincipalNormalizer.IsValid)
            .WithMessage("Principal phải có dạng loại:giá-trị (loại là chữ thường, ví dụ user, group, role, department).");
    }
}

public class UploadDocumentCommandHandler(
    IRepository<Document> documents,
    IRepository<IngestJob> jobs,
    IRepository<Connector> connectors,
    IRepository<DocumentAcl> acls,
    FolderService folderService,
    IFileStore files,
    IUnitOfWork uow,
    IIngestSignal signal) : IRequestHandler<UploadDocumentCommand, Result<UploadDocumentResultDto>>
{
    public async Task<Result<UploadDocumentResultDto>> Handle(UploadDocumentCommand request, CancellationToken ct)
    {
        // Connector quyết định tenant của tài liệu; connector của tenant khác không tìm thấy được (query filter).
        var source = await connectors.FirstOrDefaultAsync(
            c => c.IsEnabled && (request.ConnectorId == null ? c.Type == ConnectorType.Manual : c.Id == request.ConnectorId),
            c => new { c.Id, c.TenantId }, ct);
        if (source is null)
            return Result<UploadDocumentResultDto>.Failure("Nguồn nạp không tồn tại hoặc đã bị tắt.");
        var connectorId = source.Id;

        // null = không đụng tới ACL hiện có; danh sách (kể cả rỗng) = thay toàn bộ ACL thủ công của tài liệu.
        var acl = request.Acl is null ? null : PrincipalNormalizer.NormalizeAll(request.Acl);

        if (!FolderPath.TryParse(request.Path, out var segments, out var pathError))
            return Result<UploadDocumentResultDto>.Failure(pathError!);

        var stored = await files.SaveAsync(request.Content, ct);
        if (stored.Size == 0)
            return Result<UploadDocumentResultDto>.Failure("File rỗng.");

        // Cùng nguồn + cùng nội dung với một phiên bản đang hiệu lực → không tạo bản mới (idempotent).
        var existing = await documents.FirstOrDefaultAsync(
            d => d.ConnectorId == connectorId && d.ContentHash == stored.Hash && d.IsCurrent,
            d => new { d.Id, d.Status, d.Version, d.FolderId }, ct);
        if (existing is not null)
        {
            if (acl is not null) await ReplaceManualAclAsync(existing.Id, acl, ct);
            if (segments.Count > 0) await MoveToPathAsync(existing.Id, existing.FolderId, source.TenantId, segments, ct);

            if (existing.Status != DocumentStatus.Failed)
                return Result<UploadDocumentResultDto>.Success(
                    new UploadDocumentResultDto(existing.Id, existing.Status, AlreadyExisted: true, existing.Version));

            // Lần trước lỗi: cho xử lý lại.
            var failed = await documents.GetByIdAsync(existing.Id, ct);
            failed!.Status = DocumentStatus.Pending;
            documents.Update(failed);
            await jobs.AddAsync(new IngestJob { DocumentId = failed.Id }, ct);
            await uow.SaveChangesAsync(ct);
            signal.Notify();
            return Result<UploadDocumentResultDto>.Success(
                new UploadDocumentResultDto(failed.Id, DocumentStatus.Pending, AlreadyExisted: true, failed.Version));
        }

        // Không có mã từ hệ thống gốc thì tên file là khoá: tải lại file cùng tên mà nội dung khác sẽ thành phiên bản mới, không ghi đè.
        var externalId = request.ExternalId ?? VersionKey(request.FileName);

        var document = new Document
        {
            ConnectorId = connectorId,
            TenantId = source.TenantId,
            ExternalId = externalId,
            Title = string.IsNullOrWhiteSpace(request.Title) ? Path.GetFileNameWithoutExtension(request.FileName) : request.Title.Trim(),
            ContentHash = stored.Hash,
            FilePath = stored.Path,
            MimeType = FileTypes.GetMimeType(request.FileName)!,
            FileSize = stored.Size,
            Acls = (acl ?? []).Select(p => new DocumentAcl { Principal = p, Source = AclSource.Manual }).ToList()
        };

        // Cùng ExternalId nhưng nội dung khác → phiên bản mới, bản đang hiệu lực trở thành bản cũ.
        var previousId = await documents.FirstOrDefaultAsync(
            d => d.ConnectorId == connectorId && d.ExternalId == externalId && d.IsCurrent,
            d => (long?)d.Id, ct);
        var previous = previousId is { } id ? await documents.GetByIdAsync(id, ct) : null;

        // Có path thì theo path; không có thì bản mới ở lại thư mục của bản cũ.
        document.FolderId = previous?.FolderId;
        if (segments.Count > 0)
        {
            var folder = await folderService.EnsurePathAsync(source.TenantId, segments, ct);
            if (!folder.IsSuccess) return Result<UploadDocumentResultDto>.Failure(folder.Error!);
            document.FolderId = folder.Value;
        }

        if (previous is null)
            await AddNewDocumentAsync(document, ct);
        else
            await AddNewVersionAsync(previous, document, ct);

        // Bản mới giữ quyền đã chia sẻ và nhận quyền kế thừa từ thư mục chứa nó.
        if (previous is not null) await folderService.CarryOverSharesAsync(previous.Id, document.Id, ct);
        if (document.FolderId is not null) await folderService.RefreshDocumentsAsync(source.TenantId, [document.Id], ct);

        signal.Notify();
        return Result<UploadDocumentResultDto>.Success(
            new UploadDocumentResultDto(document.Id, document.Status, AlreadyExisted: false, document.Version));
    }

    /// <summary>Tải lại đúng nội dung đã có nhưng kèm path khác: chuyển tài liệu sang thư mục đó.</summary>
    private async Task MoveToPathAsync(long documentId, long? currentFolderId, long tenantId, IReadOnlyList<string> segments, CancellationToken ct)
    {
        var folder = await folderService.EnsurePathAsync(tenantId, segments, ct);
        if (!folder.IsSuccess || folder.Value == currentFolderId) return;

        var current = await documents.GetByIdAsync(documentId, ct);
        if (current is null) return;
        current.FolderId = folder.Value;
        documents.Update(current);
        await uow.SaveChangesAsync(ct);
        await folderService.RefreshDocumentsAsync(tenantId, [documentId], ct);
    }

    private static string VersionKey(string fileName)
    {
        var name = Path.GetFileName(fileName).Trim().ToLowerInvariant();
        return name.Length <= UploadDocumentCommandValidator.MaxExternalIdLength ? name : name[..UploadDocumentCommandValidator.MaxExternalIdLength];
    }

    private Task ReplaceManualAclAsync(long documentId, IReadOnlyList<string> principals, CancellationToken ct) =>
        uow.ExecuteInTransactionAsync(async token =>
        {
            // Quyền thủ công được ưu tiên: dòng trùng principal từ nguồn khác (kế thừa, chia sẻ, connector) nhường chỗ để không vướng index duy nhất.
            await acls.DeleteWhereAsync(a => a.DocumentId == documentId
                && (a.Source == AclSource.Manual || principals.Contains(a.Principal)), token);
            await acls.AddRangeAsync(principals.Select(p =>
                new DocumentAcl { DocumentId = documentId, Principal = p, Source = AclSource.Manual }), token);
            await uow.SaveChangesAsync(token);
        }, ct);

    private async Task AddNewDocumentAsync(Document document, CancellationToken ct)
    {
        await documents.AddAsync(document, ct);
        await jobs.AddAsync(new IngestJob { Document = document }, ct);
        await uow.SaveChangesAsync(ct);
    }

    private Task AddNewVersionAsync(Document previous, Document document, CancellationToken ct) =>
        uow.ExecuteInTransactionAsync(async token =>
        {
            // Hạ bản cũ xuống trước rồi mới thêm bản mới, vì index duy nhất chỉ tính các bản IsCurrent.
            previous.IsCurrent = false;
            documents.Update(previous);
            await CancelPendingJobsAsync(previous.Id, token);
            await uow.SaveChangesAsync(token);

            document.Version = previous.Version + 1;
            document.PreviousVersionId = previous.Id;
            await documents.AddAsync(document, token);
            await jobs.AddAsync(new IngestJob { Document = document }, token);
            await uow.SaveChangesAsync(token);
        }, ct);

    /// <summary>Job còn chờ của bản cũ không còn ý nghĩa (đã có bản mới) nên đóng lại, đỡ tốn tài nguyên.</summary>
    private async Task CancelPendingJobsAsync(long documentId, CancellationToken ct)
    {
        var pendingIds = await jobs.ListAsync(
            j => j.DocumentId == documentId && j.State == IngestJobState.Pending,
            j => j.Id, j => j.Id, skip: 0, take: 100, ct);
        foreach (var id in pendingIds)
        {
            var job = await jobs.GetByIdAsync(id, ct);
            if (job is null) continue;
            job.State = IngestJobState.Failed;
            job.Error = "Đã có phiên bản mới hơn của tài liệu.";
            jobs.Update(job);
        }
    }
}
