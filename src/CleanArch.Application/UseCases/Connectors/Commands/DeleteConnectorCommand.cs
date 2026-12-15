using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Connectors.Commands;

/// <summary>
/// Xoá mềm connector: ngừng quét và từ chối API key. Tài liệu đã nạp vẫn giữ nguyên
/// (chỉ mất liên kết hiển thị tới nguồn), muốn gỡ tài liệu thì xoá từng tài liệu.
/// </summary>
public record DeleteConnectorCommand(long ConnectorId) : IRequest<Result<bool>>;

public class DeleteConnectorCommandHandler(IRepository<Connector> connectors, IUnitOfWork uow)
    : IRequestHandler<DeleteConnectorCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(DeleteConnectorCommand request, CancellationToken ct)
    {
        if (request.ConnectorId == Connector.ManualId)
            return Result<bool>.Failure("Không được xoá connector Manual.");

        var connector = await connectors.GetByIdAsync(request.ConnectorId, ct);
        if (connector is null) return Result<bool>.Failure(SetConnectorEnabledCommandHandler.NotFound);
        if (connector.Type == ConnectorType.Manual) return Result<bool>.Failure("Không được xoá connector Manual.");

        connector.IsEnabled = false;
        connectors.Remove(connector);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
