using System.Runtime.CompilerServices;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using System.Text;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Search;
using MediatR;

namespace CleanArch.Application.UseCases.Ask;

/// <summary>Hỏi đáp dạng luồng (FR-ASK-003): trả nguồn trước, rồi từng token. Huỷ bằng CancellationToken.</summary>
/// <param name="History">Các tin gần nhất của phiên (đã làm sạch), dùng để hiểu câu hỏi nối tiếp; null nếu hỏi độc lập.</param>
public record AskStreamQuery(string Question, IReadOnlyCollection<string> Principals, SearchFilter? Filter = null, string? UserKey = null,
    IReadOnlyList<ChatTurn>? History = null) : IStreamRequest<AskStreamEvent>;

public class AskStreamQueryHandler(HybridSearchService search, IChatModel chat, AuditRecorder audit, AskRetryPolicy? retry = null)
    : IStreamRequestHandler<AskStreamQuery, AskStreamEvent>
{
    public const string ChatMode = "chat";

    public async IAsyncEnumerable<AskStreamEvent> Handle(AskStreamQuery request, [EnumeratorCancellation] CancellationToken ct)
    {
        // Pipeline validation của MediatR không áp cho stream nên kiểm tra tại đây.
        if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > RagPrompt.MaxQuestionLength)
        {
            yield return AskStreamEvent.OfError($"Câu hỏi phải có từ 1 đến {RagPrompt.MaxQuestionLength} ký tự.");
            yield break;
        }

        // Câu xã giao hiển nhiên: trả lời ngay, không đụng tới tài liệu, không đính nguồn, không tốn lần gọi model phân loại.
        if (ChatPrompt.IsObviousSmallTalk(request.Question))
        {
            await foreach (var e in SmallTalkAsync(request, ct)) yield return e;
            yield break;
        }

        // Câu nối tiếp ("còn tháng 11?") phải thành câu độc lập thì mới tìm đúng tài liệu.
        var question = request.Question;
        if (request.History is { Count: > 0 } history && QueryRewritePrompt.NeedsRewrite(request.Question))
        {
            question = await RewriteAsync(history, request.Question, ct);
            if (question != request.Question) yield return AskStreamEvent.OfRewrite(question);
        }

        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);
        var retrieval = await RetrievalLoop.SearchAsync(search, chat, retry, question, principals, request.Filter ?? SearchFilter.None, ct);
        var outcome = retrieval.Outcome;
        if (retrieval.RetriedWith is { } retriedWith) yield return AskStreamEvent.OfRewrite(retriedWith);
        if (retrieval.SubQuestions is { } subs) yield return AskStreamEvent.OfRewrite("Tách thành: " + string.Join(" | ", subs));
        if (retrieval.AgentQueries is { } extra) yield return AskStreamEvent.OfRewrite("Tìm thêm: " + string.Join(" | ", extra));
        var hits = outcome.Hits;

        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question,
            hits.Select(h => h.ChunkId), hits.Select(h => h.DocumentId), ct);

        // Không có đoạn nào được phép: một lần gọi duy nhất, không kèm đoạn trích (xã giao đáp ngắn, hỏi tài liệu thì "không tìm thấy").
        if (hits.Count == 0)
        {
            await foreach (var e in NoDocumentsReplyAsync(request.Question, request.History, ct)) yield return e;
            yield break;
        }

        yield return AskStreamEvent.OfSources(RagPrompt.ToSources(hits));
        var answer = new StringBuilder();
        var pending = new StringBuilder();
        var decided = false;
        await foreach (var token in chat.StreamAsync(RagPrompt.Build(question, hits), ct))
        {
            answer.Append(token);
            if (decided)
            {
                yield return AskStreamEvent.OfToken(token);
                continue;
            }

            // Giữ lại phần đầu cho tới khi biết có phải câu "không tìm thấy" hay không, để không hiện nguồn sai.
            pending.Append(token);
            if (RagPrompt.NotFoundAnswer.StartsWith(pending.ToString().TrimStart(), StringComparison.OrdinalIgnoreCase)) continue;
            decided = true;
            yield return AskStreamEvent.OfToken(pending.ToString());
        }

        if (!decided)
        {
            foreach (var e in NotFoundEvents()) yield return e;
            yield break;
        }

        // Nguồn đã gửi trước khi có câu trả lời nên báo thêm nguồn nào thực sự được trích.
        var cited = RagPrompt.ResolveCited(answer.ToString(), hits.Count, outcome.HasStrongEvidence);
        if (cited.Count > 0) yield return AskStreamEvent.OfCited(cited);
        yield return AskStreamEvent.Done;
    }

    /// <summary>Không có căn cứ trong tài liệu: trả "không tìm thấy", xoá nguồn đã gửi (nếu có).</summary>
    private static IEnumerable<AskStreamEvent> NotFoundEvents()
    {
        yield return AskStreamEvent.OfSources([]);
        yield return AskStreamEvent.OfToken(RagPrompt.NotFoundAnswer);
        yield return AskStreamEvent.Done;
    }

    private async Task<string> RewriteAsync(IReadOnlyList<ChatTurn> history, string question, CancellationToken ct)
    {
        var rewritten = await chat.CompleteAsync(QueryRewritePrompt.Build(history, question), ct);
        return rewritten.IsSuccess ? QueryRewritePrompt.Parse(rewritten.Value, question) : question;
    }

    /// <summary>Giữ phần đầu câu trả lời tới khi biết có phải "không tìm thấy" hay là lời xã giao, rồi mới phát sự kiện.</summary>
    private async IAsyncEnumerable<AskStreamEvent> NoDocumentsReplyAsync(string question, IReadOnlyList<ChatTurn>? history,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var pending = new StringBuilder();
        var decided = false;
        await foreach (var token in chat.StreamAsync(ChatPrompt.BuildReply(question, history), ct))
        {
            if (decided)
            {
                yield return AskStreamEvent.OfToken(token);
                continue;
            }

            pending.Append(token);
            if (RagPrompt.NotFoundAnswer.StartsWith(pending.ToString().TrimStart(), StringComparison.OrdinalIgnoreCase)) continue;
            decided = true;
            yield return AskStreamEvent.OfMode(ChatMode);
            yield return AskStreamEvent.OfSources([]);
            yield return AskStreamEvent.OfToken(pending.ToString());
        }

        if (decided) yield return AskStreamEvent.Done;
        else foreach (var e in NotFoundEvents()) yield return e;
    }

    private async IAsyncEnumerable<AskStreamEvent> SmallTalkAsync(AskStreamQuery request, [EnumeratorCancellation] CancellationToken ct)
    {
        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question, [], [], ct);
        await foreach (var e in ChatReplyAsync(request.Question, request.History, ct)) yield return e;
    }

    private async IAsyncEnumerable<AskStreamEvent> ChatReplyAsync(string question, IReadOnlyList<ChatTurn>? history,
        [EnumeratorCancellation] CancellationToken ct)
    {
        yield return AskStreamEvent.OfMode(ChatMode);
        yield return AskStreamEvent.OfSources([]);
        var replied = false;
        await foreach (var token in chat.StreamAsync(ChatPrompt.BuildReply(question, history), ct))
        {
            replied = true;
            yield return AskStreamEvent.OfToken(token);
        }
        if (!replied) yield return AskStreamEvent.OfToken(RagPrompt.NotFoundAnswer);
        yield return AskStreamEvent.Done;
    }
}
