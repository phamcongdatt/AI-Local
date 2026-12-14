using System.Text.Json;
using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Chats.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Chats;

public record GetChatSessionQuery(string UserKey, long SessionId) : IRequest<Result<ChatSessionDetailDto>>;

public class GetChatSessionQueryHandler(IRepository<ChatSession> sessions, IRepository<ChatMessage> messages)
    : IRequestHandler<GetChatSessionQuery, Result<ChatSessionDetailDto>>
{
    private const int MaxMessages = 500;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Row(long Id, ChatRole Role, string Content, string? SourcesJson, bool IsChat, DateTime CreatedAt);

    public async Task<Result<ChatSessionDetailDto>> Handle(GetChatSessionQuery r, CancellationToken ct)
    {
        // Lọc theo UserKey ngay trong truy vấn: người khác không thể biết phiên có tồn tại hay không.
        var title = await sessions.FirstOrDefaultAsync(s => s.Id == r.SessionId && s.UserKey == r.UserKey, s => s.Title, ct);
        if (title is null) return Result<ChatSessionDetailDto>.Failure(ChatErrors.NotFound);

        var rows = await messages.ListAsync(m => m.SessionId == r.SessionId,
            m => new Row(m.Id, m.Role, m.Content, m.SourcesJson, m.IsChat, m.CreatedAt),
            m => m.Id, 0, MaxMessages, ct);

        var items = rows.Select(m => new ChatMessageDto(m.Id, m.Role == ChatRole.User ? "user" : "assistant", m.Content,
            ParseSources(m.SourcesJson), m.IsChat, m.CreatedAt)).ToList();
        return Result<ChatSessionDetailDto>.Success(new ChatSessionDetailDto(r.SessionId, title, items));
    }

    private static IReadOnlyList<AskSourceDto> ParseSources(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<AskSourceDto>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
