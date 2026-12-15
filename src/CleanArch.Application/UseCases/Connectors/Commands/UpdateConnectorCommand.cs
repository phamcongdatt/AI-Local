using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>Sửa connector: đổi tên và cấu hình (kiểu kéo) hoặc webhook (Rest). API key của Rest được giữ nguyên.</summary>
/// <param name="ConfigJson">Cấu hình mới cho connector kiểu kéo; bỏ qua với Rest.</param>
/// <param name="WebhookUrl">Webhook mới cho connector Rest (trống = bỏ webhook); bỏ qua với loại khác.</param>
public record UpdateConnectorCommand(long ConnectorId, string Name, string? ConfigJson = null, string? WebhookUrl = null)
    : IRequest<Result<bool>>;

public class UpdateConnectorCommandValidator : AbstractValidator<UpdateConnectorCommand>
{
    public UpdateConnectorCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ConfigJson).MaximumLength(8000);
        RuleFor(x => x.WebhookUrl).MaximumLength(1000)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            .When(x => !string.IsNullOrWhiteSpace(x.WebhookUrl))
            .WithMessage("Địa chỉ webhook phải là URL http hoặc https.");
    }
}

public class UpdateConnectorCommandHandler(
    IRepository<Connector> connectors,
    IUnitOfWork uow,
    IEnumerable<IConnector> implementations) : IRequestHandler<UpdateConnectorCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(UpdateConnectorCommand request, CancellationToken ct)
    {
        if (request.ConnectorId == Connector.ManualId)
            return Result<bool>.Failure("Không được sửa connector Manual.");

        var connector = await connectors.GetByIdAsync(request.ConnectorId, ct);
        if (connector is null) return Result<bool>.Failure(SetConnectorEnabledCommandHandler.NotFound);
        if (connector.Type == ConnectorType.Manual) return Result<bool>.Failure("Không được sửa connector Manual.");

        if (connector.Type == ConnectorType.Rest)
        {
            var config = RestConnectorConfig.TryParse(connector.ConfigJson) ?? new RestConnectorConfig();
            config.WebhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim();
            connector.ConfigJson = config.ToJson();
        }
        else
        {
            var implementation = implementations.FirstOrDefault(i => i.Type == connector.Type);
            if (implementation is null)
                return Result<bool>.Failure($"Loại connector {connector.Type} chưa được hỗ trợ.");

            // Cấu hình sai thì báo ngay thay vì để worker lỗi âm thầm mỗi lượt quét.
            var tested = await implementation.TestAsync(new ConnectorContext(connector.Id, request.ConfigJson), ct);
            if (!tested.IsSuccess) return Result<bool>.Failure(tested.Error!);
            connector.ConfigJson = request.ConfigJson;
        }

        connector.Name = request.Name.Trim();
        connectors.Update(connector);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
