using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Chats;

public record RenameChatSessionCommand(string UserKey, long SessionId, string Title) : IRequest<Result<bool>>;

public class RenameChatSessionCommandValidator : AbstractValidator<RenameChatSessionCommand>
{
    public RenameChatSessionCommandValidator() =>
        RuleFor(x => x.Title).NotEmpty().MaximumLength(ChatTitle.MaxLength);
}

public class RenameChatSessionCommandHandler(IRepository<ChatSession> sessions, IUnitOfWork uow)
    : IRequestHandler<RenameChatSessionCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(RenameChatSessionCommand r, CancellationToken ct)
    {
        var session = await sessions.GetByIdAsync(r.SessionId, ct);
        if (session is null || session.UserKey != r.UserKey) return Result<bool>.Failure(ChatErrors.NotFound);

        session.Title = r.Title.Trim();
        sessions.Update(session);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
