using System.Runtime.CompilerServices;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Ai;

public class OllamaChatModel(IChatClient client, ILogger<OllamaChatModel> logger) : IChatModel
{
    public async Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
    {
        try
        {
            var response = await client.GetResponseAsync(ToMessages(messages), cancellationToken: ct);
            return Result<string>.Success(response.Text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Gọi chat model thất bại");
            return Result<string>.Failure("Không gọi được chat model.");
        }
    }

    public async IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatTurn> messages, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var update in client.GetStreamingResponseAsync(ToMessages(messages), cancellationToken: ct))
        {
            if (!string.IsNullOrEmpty(update.Text))
                yield return update.Text;
        }
    }

    private static List<ChatMessage> ToMessages(IReadOnlyList<ChatTurn> turns) =>
        turns.Select(t => new ChatMessage(ToRole(t.Role), t.Content)).ToList();

    private static ChatRole ToRole(ChatTurnRole role) => role switch
    {
        ChatTurnRole.System => ChatRole.System,
        ChatTurnRole.Assistant => ChatRole.Assistant,
        _ => ChatRole.User
    };
}
