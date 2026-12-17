using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Acl;
using CleanArch.Application.UseCases.Connectors.DTOs;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>
/// Chạy một lượt đồng bộ: với mỗi connector đang bật, liệt kê thay đổi, nạp qua <see cref="UploadDocumentCommand"/>
/// (nên vẫn chống trùng và tạo phiên bản như upload thường) rồi đồng bộ ACL nguồn qua <see cref="SyncConnectorAclCommand"/>.
/// </summary>
/// <param name="ConnectorId">null = mọi connector đang bật (trừ Manual).</param>
public record RunConnectorSyncCommand(long? ConnectorId = null) : IRequest<Result<IReadOnlyList<ConnectorSyncResultDto>>>;

public class RunConnectorSyncCommandHandler(
    IRepository<Connector> connectors,
    IRepository<Document> documents,
    IRepository<ConnectorRun> runs,
    IEnumerable<IConnector> implementations,
    ISender sender,
    IUnitOfWork uow,
    TimeProvider clock,
    ILogger<RunConnectorSyncCommandHandler> logger,
    ITenantContext? tenant = null)
    : IRequestHandler<RunConnectorSyncCommand, Result<IReadOnlyList<ConnectorSyncResultDto>>>
{
    private const int MaxErrorLength = 2000;

    public async Task<Result<IReadOnlyList<ConnectorSyncResultDto>>> Handle(RunConnectorSyncCommand request, CancellationToken ct)
    {
        // Chỉ connector kiểu kéo (có cài đặt IConnector); Manual/Rest là kiểu đẩy nên không có gì để quét.
        var supportedTypes = implementations.Select(i => i.Type).ToList();
        var targets = await connectors.ListAsync(
            c => c.IsEnabled && supportedTypes.Contains(c.Type) && (request.ConnectorId == null || c.Id == request.ConnectorId),
            c => new { c.Id, c.Type, c.ConfigJson, c.TenantId }, c => c.Id, 0, 1000, ct);

        var results = new List<ConnectorSyncResultDto>(targets.Count);
        foreach (var target in targets)
        {
            ct.ThrowIfCancellationRequested();
            // Mỗi connector chạy trong tenant của nó để mọi truy vấn và bản ghi (kể cả audit) thuộc đúng tenant.
            using var scope = tenant?.Enter(target.TenantId);
            var startedAt = clock.GetUtcNow().UtcDateTime;
            var context = new ConnectorContext(target.Id, target.ConfigJson);
            var connector = implementations.FirstOrDefault(i => i.Type == target.Type);
            var result = connector is null
                ? new ConnectorSyncResultDto(target.Id, 0, 0, 0, 0, $"Chưa có cài đặt cho loại connector {target.Type}.")
                : await SyncOneAsync(connector, context, ct);
            await RecordRunAsync(result, startedAt, ct);
            results.Add(result);
        }
        return Result<IReadOnlyList<ConnectorSyncResultDto>>.Success(results);
    }

    private async Task<ConnectorSyncResultDto> SyncOneAsync(IConnector connector, ConnectorContext context, CancellationToken ct)
    {
        var listed = await connector.ListChangesAsync(context, ct);
        if (!listed.IsSuccess)
            return new ConnectorSyncResultDto(context.ConnectorId, 0, 0, 0, 0, listed.Error);

        int ingested = 0, skipped = 0, failed = 0;
        foreach (var change in listed.Value!)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (await IsUnchangedAsync(context.ConnectorId, change, ct)) { skipped++; continue; }
                if (await IngestAsync(connector, context, change, ct)) ingested++; else failed++;

            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Một file lỗi (khoá, bị xoá giữa chừng...) không được chặn các file còn lại.
                failed++;
                logger.LogWarning(ex, "Connector {ConnectorId} không nạp được {ExternalId}", context.ConnectorId, change.ExternalId);
            }
        }

        await MarkSyncedAsync(context.ConnectorId, ct);
        return new ConnectorSyncResultDto(context.ConnectorId, listed.Value!.Count, ingested, skipped, failed);
    }

    /// <summary>Thư mục cha trong ExternalId của watch folder (ví dụ <c>Hợp đồng/2026/a.pdf</c> → <c>Hợp đồng/2026</c>); file ở gốc thì không có.</summary>
    private static string? DirectoryOf(string externalId)
    {
        var slash = externalId.LastIndexOf('/');
        if (slash <= 0) return null;
        var directory = externalId[..slash];
        // Quá sâu hoặc tên không hợp lệ thì để tài liệu chưa phân loại chứ không bỏ lỡ file.
        return FolderPath.TryParse(directory, out var segments, out _) && segments.Count > 0 ? directory : null;
    }

    /// <summary>Đã nạp cùng ExternalId, cùng kích thước, và nguồn không sửa sau lần nạp đó thì không cần đọc lại file.</summary>
    private async Task<bool> IsUnchangedAsync(long connectorId, ConnectorChange change, CancellationToken ct)
    {
        var current = await documents.FirstOrDefaultAsync(
            d => d.ConnectorId == connectorId && d.ExternalId == change.ExternalId && d.IsCurrent,
            d => new { d.FileSize, d.CreatedAt }, ct);
        return current is not null && current.FileSize == change.Size && change.ModifiedUtc <= current.CreatedAt;
    }

    private async Task<bool> IngestAsync(IConnector connector, ConnectorContext context, ConnectorChange change, CancellationToken ct)
    {
        await using var content = await connector.FetchAsync(context, change, ct);
        var uploaded = await sender.Send(new UploadDocumentCommand(
            change.FileName, content, ConnectorId: context.ConnectorId, ExternalId: change.ExternalId,
            Path: connector.Type == ConnectorType.WatchFolder ? DirectoryOf(change.ExternalId) : null), ct);
        if (!uploaded.IsSuccess)
        {
            logger.LogWarning("Connector {ConnectorId} bị từ chối {ExternalId}: {Error}", context.ConnectorId, change.ExternalId, uploaded.Error);
            return false;
        }

        var acl = await sender.Send(new SyncConnectorAclCommand(uploaded.Value!.DocumentId, connector.MapAcl(context, change)), ct);
        return acl.IsSuccess;
    }

    private async Task MarkSyncedAsync(long connectorId, CancellationToken ct)
    {
        var entity = await connectors.GetByIdAsync(connectorId, ct);
        if (entity is null) return;
        entity.LastSyncAt = clock.GetUtcNow().UtcDateTime;
        connectors.Update(entity);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Ghi nhật ký lần chạy (FR-CON-008) để quản trị xem lại thay vì chỉ thấy mốc LastSyncAt.</summary>
    private async Task RecordRunAsync(ConnectorSyncResultDto result, DateTime startedAt, CancellationToken ct)
    {
        await runs.AddAsync(new ConnectorRun
        {
            ConnectorId = result.ConnectorId,
            StartedAt = startedAt,
            FinishedAt = clock.GetUtcNow().UtcDateTime,
            Scanned = result.Scanned,
            Ingested = result.Ingested,
            Skipped = result.Skipped,
            Failed = result.Failed,
            Error = result.Error is { Length: > MaxErrorLength } e ? e[..MaxErrorLength] : result.Error
        }, ct);
        await uow.SaveChangesAsync(ct);
    }
}
