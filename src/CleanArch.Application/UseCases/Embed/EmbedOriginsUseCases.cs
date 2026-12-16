using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Embed;

/// <summary>Danh sách origin được nhúng widget của một tenant (superadmin xem).</summary>
public record ListEmbedOriginsQuery(long TenantId) : IRequest<Result<IReadOnlyList<string>>>;

/// <summary>Origin được phép nhúng theo mã tenant; không có tenant hoặc tenant bị khoá thì rỗng (không ai được nhúng).</summary>
public record GetEmbedFrameAncestorsQuery(string TenantCode) : IRequest<IReadOnlyList<string>>;

/// <summary>Thay toàn bộ danh sách origin được nhúng của tenant (rỗng = không cho ai nhúng).</summary>
public record ReplaceEmbedOriginsCommand(long TenantId, IReadOnlyList<string> Origins) : IRequest<Result<IReadOnlyList<string>>>;

public class ReplaceEmbedOriginsCommandValidator : AbstractValidator<ReplaceEmbedOriginsCommand>
{
    public const int MaxOrigins = 50;

    public ReplaceEmbedOriginsCommandValidator()
    {
        RuleFor(x => x.Origins).NotNull();
        RuleFor(x => x.Origins.Count).LessThanOrEqualTo(MaxOrigins).When(x => x.Origins is not null);
        RuleForEach(x => x.Origins).Must(o => EmbedOrigin.TryNormalize(o, out _))
            .WithMessage("Origin phải có dạng https://ten-mien[:cong], không có đường dẫn và không dùng ký tự *.");
    }
}

public class EmbedOriginsHandlers(IRepository<Tenant> tenants, IRepository<TenantEmbedOrigin> origins, IUnitOfWork uow)
    : IRequestHandler<ListEmbedOriginsQuery, Result<IReadOnlyList<string>>>,
      IRequestHandler<GetEmbedFrameAncestorsQuery, IReadOnlyList<string>>,
      IRequestHandler<ReplaceEmbedOriginsCommand, Result<IReadOnlyList<string>>>
{
    public const string TenantNotFound = "Không tìm thấy tenant.";
    private const int MaxRows = ReplaceEmbedOriginsCommandValidator.MaxOrigins;

    public async Task<Result<IReadOnlyList<string>>> Handle(ListEmbedOriginsQuery request, CancellationToken ct)
    {
        if (!await tenants.AnyAsync(t => t.Id == request.TenantId, ct)) return Result<IReadOnlyList<string>>.Failure(TenantNotFound);
        return Result<IReadOnlyList<string>>.Success(await Load(request.TenantId, ct));
    }

    public async Task<IReadOnlyList<string>> Handle(GetEmbedFrameAncestorsQuery request, CancellationToken ct)
    {
        var code = request.TenantCode.Trim().ToLowerInvariant();
        var tenantId = await tenants.FirstOrDefaultAsync(t => t.Code == code && t.IsActive, t => (long?)t.Id, ct);
        return tenantId is { } id ? await Load(id, ct) : [];
    }

    public async Task<Result<IReadOnlyList<string>>> Handle(ReplaceEmbedOriginsCommand request, CancellationToken ct)
    {
        if (!await tenants.AnyAsync(t => t.Id == request.TenantId, ct)) return Result<IReadOnlyList<string>>.Failure(TenantNotFound);

        IReadOnlyList<string> normalized = request.Origins
            .Select(o => EmbedOrigin.TryNormalize(o, out var n) ? n : "")
            .Where(o => o.Length > 0).Distinct().Order().ToList();

        await uow.ExecuteInTransactionAsync(async token =>
        {
            await origins.DeleteWhereAsync(o => o.TenantId == request.TenantId, token);
            await origins.AddRangeAsync(normalized.Select(o => new TenantEmbedOrigin { TenantId = request.TenantId, Origin = o }), token);
            await uow.SaveChangesAsync(token);
        }, ct);
        return Result<IReadOnlyList<string>>.Success(normalized);
    }

    private async Task<IReadOnlyList<string>> Load(long tenantId, CancellationToken ct) =>
        await origins.ListAsync(o => o.TenantId == tenantId, o => o.Origin, o => o.Origin, 0, MaxRows, ct);
}
