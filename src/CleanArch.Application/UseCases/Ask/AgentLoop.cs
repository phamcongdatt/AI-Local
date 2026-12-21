using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;

namespace CleanArch.Application.UseCases.Ask;

/// <summary>
/// Vòng agent nhẹ: model xem các đoạn đã tìm, nếu thiếu ý thì nêu câu cần tìm thêm; tìm rồi đánh giá lại, tối đa
/// <see cref="AskRetryPolicy.AgentMaxSteps"/> vòng. Mọi lần tìm vẫn qua <see cref="HybridSearchService"/> nên luôn lọc theo quyền.
/// </summary>
public static class AgentLoop
{
    /// <param name="Queries">Các câu đã tìm thêm (rỗng nếu model thấy đã đủ).</param>
    public record Result(SearchOutcome Outcome, IReadOnlyList<string> Queries);

    /// <summary>Chỉ chạy khi tìm còn yếu hoặc câu có dấu hiệu nhiều ý, và đã có ít nhất một đoạn (không có đoạn nào là việc của vòng viết lại).</summary>
    internal static bool ShouldRun(AskRetryPolicy? policy, string question, SearchOutcome outcome) =>
        policy is { Enabled: true, AgentEnabled: true, AgentMaxSteps: > 0 }
        && outcome.Hits.Count > 0
        && (!outcome.HasStrongEvidence || QuestionDecomposition.LooksMultiPart(question))
        && TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize(question)).Count >= policy.MinTermsToRetry;

    public static async Task<Result> ExtendAsync(HybridSearchService search, IChatModel chat, AskRetryPolicy policy, string question,
        SearchOutcome current, IReadOnlyCollection<string> principals, SearchFilter filter, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(policy.Budget);

        var searched = new List<string> { question };
        var extra = new List<string>();
        try
        {
            for (var step = 0; step < policy.AgentMaxSteps; step++)
            {
                var reply = await chat.CompleteAsync(AgentStepPrompt.Build(question, current.Hits, [.. searched.Skip(1)]), budget.Token);
                var query = reply.IsSuccess ? AgentStepPrompt.Parse(reply.Value, searched) : null;
                if (query is null) break;

                searched.Add(query);
                var found = await RetrievalLoop.Search(search, query, principals, filter, policy.ChunksPerSubQuestion, budget.Token);
                extra.Add(query);
                current = Append(current, found, policy.DecomposedContextChunks);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Hết thời gian của vòng agent: dùng kết quả đang có.
        }
        return new Result(current, extra);
    }

    /// <summary>Giữ các đoạn đã có, thêm đoạn mới (loại trùng) tới đủ <paramref name="max"/>.</summary>
    private static SearchOutcome Append(SearchOutcome current, SearchOutcome found, int max)
    {
        var hits = current.Hits.Concat(found.Hits).DistinctBy(h => h.ChunkId).Take(max).ToList();
        return new SearchOutcome(hits, current.HasStrongEvidence || found.HasStrongEvidence);
    }
}
