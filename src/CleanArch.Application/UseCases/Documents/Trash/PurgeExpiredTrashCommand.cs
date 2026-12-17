using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>Xoá vĩnh viễn tài liệu đã nằm trong thùng rác quá hạn. Chạy ở chế độ hệ thống (mọi tenant), trả về số tài liệu đã xoá.</summary>
public record PurgeExpiredTrashCommand : IRequest<Result<int>>;

public class PurgeExpiredTrashCommandHandler(
    IDocumentTrashStore trash, IFileStore files, TimeProvider clock, AuditRecorder audit,
    ILogger<PurgeExpiredTrashCommandHandler> logger, ITenantContext? tenant = null)
    : IRequestHandler<PurgeExpiredTrashCommand, Result<int>>
{
    /// <summary>Người dùng ghi trong nhật ký cho việc xoá tự động (không có người thao tác).</summary>
    public const string SystemUser = "system";

    public async Task<Result<int>> Handle(PurgeExpiredTrashCommand request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expired = await trash.FindTrashedAsync(d => d.PurgeAt != null && d.PurgeAt <= now, ct);
        if (expired.Count == 0) return Result<int>.Success(0);

        // Chụp thông tin cần ghi nhật ký trước khi xoá, vì sau đó không còn bản ghi để đọc.
        var byTenant = expired
            .GroupBy(d => d.TenantId)
            .Select(g => (TenantId: g.Key, Ids: g.Select(d => d.Id).ToList(),
                Text: $"Quá {TrashPolicy.RetentionDays} ngày trong thùng rác: " + string.Join("; ", g.Select(d => $"{d.Title} (v{d.Version})"))))
            .ToList();

        var unusedFiles = await trash.PurgeAsync(expired, ct);
        foreach (var path in unusedFiles) await files.DeleteAsync(path, ct);

        // Mỗi tenant ghi trong phạm vi của nó để nhật ký thuộc đúng tenant (quản trị tenant khác không thấy).
        foreach (var group in byTenant)
        {
            using var scope = tenant?.Enter(group.TenantId);
            await audit.RecordAsync(SystemUser, AuditActions.DocumentPurge, group.Text, [], group.Ids, ct);
        }

        logger.LogInformation("Đã xoá vĩnh viễn {Count} tài liệu quá hạn trong thùng rác: {Ids}",
            expired.Count, string.Join(',', expired.Select(d => d.Id)));
        return Result<int>.Success(expired.Count);
    }
}
