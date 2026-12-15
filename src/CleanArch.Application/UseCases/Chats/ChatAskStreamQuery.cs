using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using CleanArch.Application.Interfaces;
using MediatR;

namespace CleanArch.Application.UseCases.Chats;

/// <summary>Hỏi đáp trong một phiên: tạo phiên nếu chưa có, chạy luồng hỏi đáp và lưu câu hỏi, câu trả lời.</summary>
public record ChatAskStreamQuery(string Question, IReadOnlyCollection<string> Principals, SearchFilter? Filter,
    string UserKey, long? SessionId) : IStreamRequest<AskStreamEvent>;

public class ChatAskStreamQueryHandler(ISender sender, IRepository<ChatSession> sessions, IRepository<ChatMessage> messages,
    IUnitOfWork uow, TimeProvider clock) : IStreamRequestHandler<ChatAskStreamQuery, AskStreamEvent>
{
    private const int SavedSnippetLength = 300;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async IAsyncEnumerable<AskStreamEvent> Handle(ChatAskStreamQuery request, [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > RagPrompt.MaxQuestionLength)
        {
            yield return AskStreamEvent.OfError($"Câu hỏi phải có từ 1 đến {RagPrompt.MaxQuestionLength} ký tự.");
            yield break;
        }

        var session = request.SessionId is { } id ? await sessions.GetByIdAsync(id, ct) : await CreateSessionAsync(request, ct);
        if (session is null || session.UserKey != request.UserKey)
        {
            yield return AskStreamEvent.OfError(ChatErrors.NotFound);
            yield break;
        }
        if (request.SessionId is null) yield return AskStreamEvent.OfSession(session.Id, session.Title);

        // Nạp lịch sử TRƯỚC khi lưu tin mới, nếu không câu hỏi hiện tại sẽ lọt vào lịch sử.
        var history = request.SessionId is null ? [] : await LoadHistoryAsync(session.Id, ct);

        var answer = new StringBuilder();
        IReadOnlyList<AskSourceDto> sources = [];
        IReadOnlyList<int> citedIndexes = [];
        var isChat = false;
        var failed = false;
        try
        {
            var inner = new AskStreamQuery(request.Question, request.Principals, request.Filter, request.UserKey, history);
            await foreach (var e in sender.CreateStream(inner, ct))
            {
                switch (e.Type)
                {
                    case "token": answer.Append(e.Text); break;
                    case "sources": sources = e.Sources ?? []; break;
                    case "cited": citedIndexes = e.Cited ?? []; break;
                    case "mode": isChat = e.Text == AskStreamQueryHandler.ChatMode; break;
                    case "error": failed = true; break;
                }
                yield return e;
            }
        }
        finally
        {
            // Lưu cả khi người dùng bấm Dừng hoặc ngắt kết nối: giữ phần đã sinh được.
            await SaveAsync(session, request.Question, failed ? "" : answer.ToString(), sources, citedIndexes, isChat);
        }
    }

    private sealed record Row(ChatRole Role, string Content);

    private async Task<IReadOnlyList<ChatTurn>> LoadHistoryAsync(long sessionId, CancellationToken ct)
    {
        var recent = await messages.ListAsync(m => m.SessionId == sessionId, m => new Row(m.Role, m.Content),
            m => m.Id, 0, ConversationHistory.MaxMessages, ct, descending: true);
        return recent.AsEnumerable().Reverse()
            .Select(m => new ChatTurn(m.Role == ChatRole.User ? ChatTurnRole.User : ChatTurnRole.Assistant, ConversationHistory.Clean(m.Content)))
            .Where(t => t.Content.Length > 0)
            .ToList();
    }

    private async Task<ChatSession> CreateSessionAsync(ChatAskStreamQuery request, CancellationToken ct)
    {
        var session = new ChatSession
        {
            UserKey = request.UserKey,
            Title = ChatTitle.FromQuestion(request.Question),
            LastActivityAt = clock.GetUtcNow().UtcDateTime
        };
        await sessions.AddAsync(session, ct);
        await uow.SaveChangesAsync(ct);
        return session;
    }

    private async Task SaveAsync(ChatSession session, string question, string answer, IReadOnlyList<AskSourceDto> sources,
        IReadOnlyList<int> citedIndexes, bool isChat)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var toSave = new List<ChatMessage>
        {
            new() { SessionId = session.Id, Role = ChatRole.User, Content = question, CreatedAt = now }
        };

        var text = answer.Trim();
        if (text.Length > 0)
        {
            // Lưu đúng nguồn server đã báo "cited" (kể cả trường hợp model quên ghi [n] mà bằng chứng mạnh).
            var cited = isChat ? new List<AskSourceDto>() : (citedIndexes.Count > 0 ? sources.Where(s => citedIndexes.Contains(s.Index)).ToList() : RagPrompt.KeepCited(text, sources))
                .Select(s => s with { Snippet = s.Snippet.Length <= SavedSnippetLength ? s.Snippet : s.Snippet[..SavedSnippetLength] + "…" })
                .ToList();
            toSave.Add(new ChatMessage
            {
                SessionId = session.Id, Role = ChatRole.Assistant, Content = text, IsChat = isChat, CreatedAt = now,
                SourcesJson = cited.Count > 0 ? JsonSerializer.Serialize(cited, Json) : null
            });
        }

        session.LastActivityAt = now;
        sessions.Update(session);
        await messages.AddRangeAsync(toSave, CancellationToken.None);
        await uow.SaveChangesAsync(CancellationToken.None);
    }
}
