using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Chats.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Chats;

public record ListChatSessionsQuery(string UserKey) : IRequest<Result<IReadOnlyList<ChatSessionDto>>>;

public class ListChatSessionsQueryHandler(IRepository<ChatSession> sessions)
    : IRequestHandler<ListChatSessionsQuery, Result<IReadOnlyList<ChatSessionDto>>>
{
    private const int MaxSessions = 200;

    public async Task<Result<IReadOnlyList<ChatSessionDto>>> Handle(ListChatSessionsQuery r, CancellationToken ct)
    {
        var items = await sessions.ListAsync(s => s.UserKey == r.UserKey,
            s => new ChatSessionDto(s.Id, s.Title, s.LastActivityAt),
            s => s.LastActivityAt, 0, MaxSessions, ct, descending: true);
        return Result<IReadOnlyList<ChatSessionDto>>.Success(items);
    }
}
