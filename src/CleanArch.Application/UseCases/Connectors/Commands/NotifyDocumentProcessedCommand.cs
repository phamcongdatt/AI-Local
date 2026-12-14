using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>
/// Báo webhook khi job nạp đã kết thúc hẳn (xong hoặc thất bại hết lượt thử). Chỉ áp dụng cho tài liệu của connector Rest
/// có cấu hình <c>WebhookUrl</c>; gửi một lần, không giữ trạng thái giao.
/// </summary>
/// <returns>true nếu đã gửi webhook.</returns>
public record NotifyDocumentProcessedCommand(long JobId) : IRequest<Result<bool>>;

public class NotifyDocumentProcessedCommandHandler(
    IRepository<IngestJob> jobs,
    IRepository<Document> documents,
    IRepository<Connector> connectors,
    IWebhookSender webhook) : IRequestHandler<NotifyDocumentProcessedCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(NotifyDocumentProcessedCommand request, CancellationToken ct)
    {
        var job = await jobs.FirstOrDefaultAsync(j => j.Id == request.JobId, j => new { j.DocumentId, j.State }, ct);
        if (job is null || job.State is not (IngestJobState.Done or IngestJobState.Failed))
            return Result<bool>.Success(false);

        var doc = await documents.FirstOrDefaultAsync(d => d.Id == job.DocumentId,
            d => new { d.Id, d.ConnectorId, d.ExternalId, d.Version, d.Status }, ct);
        if (doc is null) return Result<bool>.Success(false);

        var connector = await connectors.FirstOrDefaultAsync(
            c => c.Id == doc.ConnectorId && c.IsEnabled && c.Type == ConnectorType.Rest, c => c.ConfigJson, ct);
        var url = RestConnectorConfig.TryParse(connector)?.WebhookUrl;
        if (string.IsNullOrWhiteSpace(url)) return Result<bool>.Success(false);

        // Không kèm nội dung lỗi chi tiết để khỏi lộ thông tin nội bộ ra hệ thống ngoài.
        return await webhook.SendAsync(url, new
        {
            documentId = doc.Id,
            externalId = doc.ExternalId,
            version = doc.Version,
            status = job.State == IngestJobState.Done ? "done" : "failed"
        }, ct);
    }
}
