using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Connectors.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <param name="ConfigJson">Cấu hình cho connector kiểu kéo (watch folder). Bỏ qua với Rest.</param>
/// <param name="WebhookUrl">Địa chỉ webhook của connector Rest; bỏ trống thì không gọi webhook.</param>
public record CreateConnectorCommand(string Name, ConnectorType Type, string? ConfigJson = null, string? WebhookUrl = null)
    : IRequest<Result<CreatedConnectorDto>>;

public class CreateConnectorCommandValidator : AbstractValidator<CreateConnectorCommand>
{
    public CreateConnectorCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Type).IsInEnum().NotEqual(ConnectorType.Manual)
            .WithMessage("Không tạo thêm connector Manual.");
        RuleFor(x => x.ConfigJson).MaximumLength(8000);
        RuleFor(x => x.WebhookUrl).MaximumLength(1000)
            .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            .When(x => !string.IsNullOrWhiteSpace(x.WebhookUrl))
            .WithMessage("Địa chỉ webhook phải là URL http hoặc https.");
    }
}

public class CreateConnectorCommandHandler(
    IRepository<Connector> connectors,
    IUnitOfWork uow,
    IEnumerable<IConnector> implementations) : IRequestHandler<CreateConnectorCommand, Result<CreatedConnectorDto>>
{
    public async Task<Result<CreatedConnectorDto>> Handle(CreateConnectorCommand request, CancellationToken ct)
    {
        string? apiKey = null;
        string? configJson;

        if (request.Type == ConnectorType.Rest)
        {
            apiKey = RestConnectorConfig.GenerateApiKey();
            configJson = new RestConnectorConfig
            {
                ApiKeyHash = RestConnectorConfig.HashApiKey(apiKey),
                WebhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim()
            }.ToJson();
        }
        else
        {
            var implementation = implementations.FirstOrDefault(i => i.Type == request.Type);
            if (implementation is null)
                return Result<CreatedConnectorDto>.Failure($"Loại connector {request.Type} chưa được hỗ trợ.");

            // Cấu hình sai thì báo ngay lúc tạo thay vì để worker lỗi âm thầm mỗi lượt quét.
            var tested = await implementation.TestAsync(new ConnectorContext(0, request.ConfigJson), ct);
            if (!tested.IsSuccess) return Result<CreatedConnectorDto>.Failure(tested.Error!);
            configJson = request.ConfigJson;
        }

        var connector = new Connector { Name = request.Name.Trim(), Type = request.Type, ConfigJson = configJson };
        await connectors.AddAsync(connector, ct);
        await uow.SaveChangesAsync(ct);
        return Result<CreatedConnectorDto>.Success(new CreatedConnectorDto(connector.Id, apiKey));
    }
}
