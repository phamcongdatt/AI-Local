using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

public record SetConnectorEnabledCommand(long ConnectorId, bool IsEnabled) : IRequest<Result<bool>>;

public class SetConnectorEnabledCommandHandler(IRepository<Connector> connectors, IUnitOfWork uow)
    : IRequestHandler<SetConnectorEnabledCommand, Result<bool>>
{
    public const string NotFound = "Không tìm thấy connector.";

    public async Task<Result<bool>> Handle(SetConnectorEnabledCommand request, CancellationToken ct)
    {
        // Connector Manual là nguồn mặc định của upload thủ công, tắt đi sẽ chặn mọi upload của quản trị.
        if (request.ConnectorId == Connector.ManualId)
            return Result<bool>.Failure("Không được bật/tắt connector Manual.");

        var connector = await connectors.GetByIdAsync(request.ConnectorId, ct);
        if (connector is null) return Result<bool>.Failure(NotFound);
        if (connector.Type == ConnectorType.Manual) return Result<bool>.Failure("Không được bật/tắt connector Manual.");

        connector.IsEnabled = request.IsEnabled;
        connectors.Update(connector);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(connector.IsEnabled);
    }
}
