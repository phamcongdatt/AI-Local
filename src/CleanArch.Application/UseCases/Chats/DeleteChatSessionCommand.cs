using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Chats;

public record DeleteChatSessionCommand(string UserKey, long SessionId) : IRequest<Result<bool>>;

/// <summary>Xoá mềm phiên; tin nhắn không còn truy cập được vì mọi truy vấn đều đi qua phiên của chủ.</summary>
public class DeleteChatSessionCommandHandler(IRepository<ChatSession> sessions, IUnitOfWork uow)
    : IRequestHandler<DeleteChatSessionCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(DeleteChatSessionCommand r, CancellationToken ct)
    {
        var session = await sessions.GetByIdAsync(r.SessionId, ct);
        if (session is null || session.UserKey != r.UserKey) return Result<bool>.Failure(ChatErrors.NotFound);

        sessions.Remove(session);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
