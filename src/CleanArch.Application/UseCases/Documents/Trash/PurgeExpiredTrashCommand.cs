using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CleanArch.Application.UseCases.Documents.Trash;

/// <summary>Xoá vĩnh viễn tài liệu đã nằm trong thùng rác quá hạn. Chạy ở chế độ hệ thống (mọi tenant), trả về số tài liệu đã xoá.</summary>
public record PurgeExpiredTrashCommand : IRequest<Result<int>>;

public class PurgeExpiredTrashCommandHandler(
    IDocumentTrashStore trash, IFileStore files, TimeProvider clock, ILogger<PurgeExpiredTrashCommandHandler> logger)
    : IRequestHandler<PurgeExpiredTrashCommand, Result<int>>
{
    public async Task<Result<int>> Handle(PurgeExpiredTrashCommand request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expired = await trash.FindTrashedAsync(d => d.PurgeAt != null && d.PurgeAt <= now, ct);
        if (expired.Count == 0) return Result<int>.Success(0);

        var unusedFiles = await trash.PurgeAsync(expired, ct);
        foreach (var path in unusedFiles) await files.DeleteAsync(path, ct);

        logger.LogInformation("Đã xoá vĩnh viễn {Count} tài liệu quá hạn trong thùng rác: {Ids}",
            expired.Count, string.Join(',', expired.Select(d => d.Id)));
        return Result<int>.Success(expired.Count);
    }
}
