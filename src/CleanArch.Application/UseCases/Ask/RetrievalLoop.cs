using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Search;

namespace CleanArch.Application.UseCases.Ask;

/// <summary>
/// Tìm tài liệu cho hỏi đáp, có tự sửa: lần đầu yếu (không có đoạn nào hoặc không có bằng chứng mạnh) thì nhờ model viết lại
/// truy vấn rồi tìm lại. Mọi lần tìm đều qua <see cref="HybridSearchService"/> nên luôn lọc theo quyền của người hỏi.
/// </summary>
public static class RetrievalLoop
{
    /// <param name="RetriedWith">Câu truy vấn viết lại đã dùng ở vòng cuối (null nếu không tìm lại).</param>
    /// <param name="SubQuestions">Các câu con khi câu hỏi đã được tách (null nếu không tách).</param>
    /// <param name="AgentQueries">Các câu agent đã tìm thêm (null nếu không chạy hoặc không cần tìm thêm).</param>
    public record Result(SearchOutcome Outcome, string? RetriedWith, IReadOnlyList<string>? SubQuestions = null,
        IReadOnlyList<string>? AgentQueries = null);

    public static async Task<Result> SearchAsync(HybridSearchService search, IChatModel chat, AskRetryPolicy? policy,
        string question, IReadOnlyCollection<string> principals, SearchFilter filter, CancellationToken ct)
    {
        var result = await FirstPassAsync(search, chat, policy, question, principals, filter, ct);
        if (!AgentLoop.ShouldRun(policy, question, result.Outcome)) return result;

        var agent = await AgentLoop.ExtendAsync(search, chat, policy!, question, result.Outcome, principals, filter, ct);
        return agent.Queries.Count == 0 ? result : result with { Outcome = agent.Outcome, AgentQueries = agent.Queries };
    }

    private static async Task<Result> FirstPassAsync(HybridSearchService search, IChatModel chat, AskRetryPolicy? policy,
        string question, IReadOnlyCollection<string> principals, SearchFilter filter, CancellationToken ct)
    {
        if (await DecomposedAsync(search, chat, policy, question, principals, filter, ct) is { } decomposed) return decomposed;

        var current = await Search(search, question, principals, filter, SearchPolicy.AskContextChunks, ct);
        if (!ShouldRetry(policy, question, current)) return new Result(current, null);

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(policy!.Budget);

        var tried = new List<string> { question };
        string? lastQuery = null;
        try
        {
            for (var round = 0; round < policy.MaxExtraRounds && ShouldRetry(policy, question, current); round++)
            {
                var reply = await chat.CompleteAsync(QueryReformulationPrompt.Build(question, tried.Skip(1).ToList()), budget.Token);
                var query = reply.IsSuccess ? QueryReformulationPrompt.Parse(reply.Value, tried) : null;
                if (query is null) break;

                tried.Add(query);
                lastQuery = query;
                current = Merge(current, await Search(search, query, principals, filter, SearchPolicy.AskContextChunks, budget.Token));
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Hết thời gian của các vòng thêm: dùng kết quả đang có.
        }
        return new Result(current, lastQuery);
    }

    internal static bool ShouldRetry(AskRetryPolicy? policy, string question, SearchOutcome outcome) =>
        policy is { Enabled: true, MaxExtraRounds: > 0 }
        && (outcome.Hits.Count == 0 || !outcome.HasStrongEvidence)
        && TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize(question)).Count >= policy.MinTermsToRetry;

    /// <summary>
    /// Câu nhiều ý: nhờ model tách thành câu con, tìm riêng từng câu rồi gộp xen kẽ để ý nào cũng có đoạn.
    /// Trả null (chạy đường thường) nếu không cần tách, model lỗi/trả rác, hoặc hết thời gian.
    /// </summary>
    private static async Task<Result?> DecomposedAsync(HybridSearchService search, IChatModel chat, AskRetryPolicy? policy,
        string question, IReadOnlyCollection<string> principals, SearchFilter filter, CancellationToken ct)
    {
        if (policy is not { Enabled: true, DecomposeEnabled: true, MaxSubQuestions: >= 2 }
            || !QuestionDecomposition.LooksMultiPart(question)) return null;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(policy.Budget);
        try
        {
            // Tách theo luật trước (không tốn lần gọi model); chỉ nhờ model khi luật không tách được chắc chắn.
            var subs = QuestionDecomposition.SplitByRule(question, policy.MaxSubQuestions);
            if (subs.Count < 2)
            {
                var reply = await chat.CompleteAsync(QuestionDecomposition.Build(question, policy.MaxSubQuestions), budget.Token);
                subs = reply.IsSuccess ? QuestionDecomposition.Parse(reply.Value, question, policy.MaxSubQuestions) : [];
            }
            if (subs.Count < 2) return null;

            var outcomes = new List<SearchOutcome>();
            foreach (var sub in subs)
                outcomes.Add(await Search(search, sub, principals, filter, policy.ChunksPerSubQuestion, budget.Token));

            var hits = Interleave(outcomes.Select(o => o.Hits).ToList(), policy.DecomposedContextChunks);
            if (hits.Count == 0) return null;
            return new Result(new SearchOutcome(hits, outcomes.Any(o => o.HasStrongEvidence)), null, subs);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Lấy lần lượt từng đoạn đầu của mỗi danh sách, loại trùng, tới đủ <paramref name="take"/>.</summary>
    private static List<ChunkHit> Interleave(IReadOnlyList<IReadOnlyList<ChunkHit>> lists, int take)
    {
        var result = new List<ChunkHit>();
        var seen = new HashSet<long>();
        for (var i = 0; result.Count < take && lists.Any(l => i < l.Count); i++)
            foreach (var list in lists)
                if (i < list.Count && result.Count < take && seen.Add(list[i].ChunkId)) result.Add(list[i]);
        return result;
    }

    internal static Task<SearchOutcome> Search(HybridSearchService search, string query,
        IReadOnlyCollection<string> principals, SearchFilter filter, int take, CancellationToken ct) =>
        search.SearchWithEvidenceAsync(query, principals, filter, take, ct,
            SearchPolicy.AskMaxChunksPerDocument, focusOnKeywordHits: true);

    /// <summary>Gộp hai lần tìm, loại trùng; lần có bằng chứng mạnh xếp trước.</summary>
    private static SearchOutcome Merge(SearchOutcome first, SearchOutcome second)
    {
        var ordered = second.HasStrongEvidence && !first.HasStrongEvidence
            ? second.Hits.Concat(first.Hits)
            : first.Hits.Concat(second.Hits);
        var hits = ordered.DistinctBy(h => h.ChunkId).Take(SearchPolicy.AskContextChunks).ToList();
        return new SearchOutcome(hits, first.HasStrongEvidence || second.HasStrongEvidence);
    }
}
