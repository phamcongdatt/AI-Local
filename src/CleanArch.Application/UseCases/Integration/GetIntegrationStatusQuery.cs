using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Integration;

public record IntegrationStatusDto(
    long TenantId, string TenantCode, string TenantName, bool TenantActive,
    IReadOnlyList<string> EmbedOrigins, int DocumentCount, IReadOnlyList<string> Problems);

/// <summary>Tình trạng tenant cho hệ thống ngoài tự kiểm tra; chỉ gọi sau khi khoá đã được xác thực. Chỉ đọc.</summary>
public record GetIntegrationStatusQuery(long TenantId) : IRequest<Result<IntegrationStatusDto>>;

public class GetIntegrationStatusQueryHandler(
    IRepository<Tenant> tenants, IRepository<TenantEmbedOrigin> origins, IRepository<Document> documents, ITenantContext tenantContext)
    : IRequestHandler<GetIntegrationStatusQuery, Result<IntegrationStatusDto>>
{
    public async Task<Result<IntegrationStatusDto>> Handle(GetIntegrationStatusQuery request, CancellationToken ct)
    {
        var tenant = await tenants.FirstOrDefaultAsync(t => t.Id == request.TenantId,
            t => new { t.Code, t.Name, t.IsActive }, ct);
        if (tenant is null) return Result<IntegrationStatusDto>.Failure("Không tìm thấy tenant.");

        using var _ = tenantContext.Enter(request.TenantId);
        var embedOrigins = await origins.ListAsync(o => o.TenantId == request.TenantId, o => o.Origin, o => o.Origin, 0, 50, ct);
        var docs = await documents.CountAsync(null, ct);

        var problems = new List<string>();
        if (!tenant.IsActive) problems.Add("Tenant đang bị khoá: mọi yêu cầu hỏi đáp và cấp token sẽ bị từ chối.");
        if (embedOrigins.Count == 0) problems.Add("Chưa đăng ký origin nhúng widget nào: trình duyệt sẽ không hiển thị widget (frame-ancestors 'none').");
        if (docs == 0) problems.Add("Tenant chưa có tài liệu nào: hỏi đáp sẽ không có kết quả.");

        return Result<IntegrationStatusDto>.Success(
            new IntegrationStatusDto(request.TenantId, tenant.Code, tenant.Name, tenant.IsActive, embedOrigins, docs, problems));
    }
}
