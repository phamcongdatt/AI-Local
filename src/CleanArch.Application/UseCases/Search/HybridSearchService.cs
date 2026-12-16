using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.Application.UseCases.Search;

/// <summary>Tìm kiếm lai: từ khoá + ngữ nghĩa gộp bằng RRF. Mọi truy cập chunk đi qua <see cref="IChunkSearch"/> nên luôn lọc ACL.</summary>
public class HybridSearchService(IChunkSearch chunkSearch, IEmbedder embedder)
{
    /// <param name="principals">Đã chuẩn hoá. Rỗng thì không trả gì.</param>
    public async Task<IReadOnlyList<ChunkHit>> SearchAsync(string query,
        IReadOnlyCollection<string> principals, SearchFilter filter, int take, CancellationToken ct) =>
        (await SearchWithEvidenceAsync(query, principals, filter, take, ct)).Hits;

    /// <summary>Như <see cref="SearchAsync"/> nhưng kèm bằng chứng câu hỏi có nhắm vào tài liệu hay không.</summary>
    public async Task<SearchOutcome> SearchWithEvidenceAsync(string query,
        IReadOnlyCollection<string> principals, SearchFilter filter, int take, CancellationToken ct,
        int? maxPerDocument = null, bool focusOnKeywordHits = false)
    {
        if (principals.Count == 0 || string.IsNullOrWhiteSpace(query)) return new SearchOutcome([], false);

        var terms = TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize(query))
            .Concat(TextNormalizer.JoinSingleDigits(query)).Distinct().ToList();
        var keyword = await chunkSearch.KeywordSearchAsync(principals, terms, filter, SearchPolicy.CandidatesPerSource, ct);
        var semantic = await SemanticAsync(query, principals, filter, ct);
        var titleHits = new List<ChunkHit>();
        if (focusOnKeywordHits)
        {
            keyword = KeepBestKeywordHits(keyword, terms.Count);
            semantic = DropWeakSemantic(keyword, semantic);
            titleHits = keyword.Where(h => TitleContainsAny(h.DocumentTitle, terms)).ToList();
        }

        var byId = new Dictionary<long, ChunkHit>();
        foreach (var hit in keyword.Concat(semantic)) byId.TryAdd(hit.ChunkId, hit);

        var hits = ReciprocalRankFusion
            .Fuse([keyword.Select(h => h.ChunkId).ToList(), semantic.Select(h => h.ChunkId).ToList(),
                // Hỏi theo chủ đề/tên tài liệu: đoạn thuộc tài liệu có tên khớp được ưu tiên (tính hai lần).
                titleHits.Select(h => h.ChunkId).ToList(), titleHits.Select(h => h.ChunkId).ToList()])
            .Select(x => byId[x.Id] with { Score = x.Score })
            .ToList();
        hits = PreferNewestDuplicate(hits);
        if (maxPerDocument is { } cap) hits = LimitPerDocument(hits, cap);
        hits = hits.Take(take).ToList();
        return new SearchOutcome(hits, IsStrongEvidence(keyword, semantic, terms.Count));
    }

    /// <summary>Khi câu hỏi có từ 2 từ khoá thật trở lên, chỉ giữ đoạn khớp nhiều từ nhất; đoạn khớp lẻ tẻ một từ chung chỉ gây nhiễu.</summary>
    private static IReadOnlyList<ChunkHit> KeepBestKeywordHits(IReadOnlyList<ChunkHit> keyword, int termCount)
    {
        if (keyword.Count == 0 || keyword[0].Score * termCount < SearchPolicy.StrongKeywordMinTerms - 0.5) return keyword;
        var best = keyword[0].Score;
        return keyword.Where(h => h.Score >= best - 1e-9).ToList();
    }

    private static bool TitleContainsAny(string title, IReadOnlyList<string> terms)
    {
        var plainTitle = TextNormalizer.RemoveDiacritics(title).ToLowerInvariant();
        return terms.Any(t => plainTitle.Contains(TextNormalizer.RemoveDiacritics(t).ToLowerInvariant(), StringComparison.Ordinal));
    }

    /// <summary>
    /// Khi đã có đoạn trúng từ khoá, bỏ các đoạn chỉ "na ná nghĩa" (cosine dưới ngưỡng mạnh) để không làm nhiễu prompt.
    /// Không có đoạn trúng từ khoá nào thì giữ nguyên, tìm ngữ nghĩa vẫn là phương án dự phòng.
    /// </summary>
    private static IReadOnlyList<ChunkHit> DropWeakSemantic(IReadOnlyList<ChunkHit> keyword, IReadOnlyList<ChunkHit> semantic)
    {
        if (keyword.Count == 0) return semantic;
        var keywordIds = keyword.Select(h => h.ChunkId).ToHashSet();
        return semantic.Where(h => keywordIds.Contains(h.ChunkId) || h.Score >= SearchPolicy.StrongSemanticScore).ToList();
    }

    /// <summary>
    /// Hai tài liệu khác nhau có đoạn giống hệt chữ (bỏ khác biệt hoa/thường, dấu, khoảng trắng) là cùng một nội dung:
    /// chỉ giữ các đoạn của tài liệu mới hơn (Id lớn hơn). Đoạn quá ngắn thì không gộp
    /// vì những dòng như tiêu đề, "Điều 1" trùng nhau là chuyện thường.
    /// </summary>
    private static List<ChunkHit> PreferNewestDuplicate(List<ChunkHit> hits)
    {
        var newestDocument = new Dictionary<string, long>();
        foreach (var h in hits)
            if (DuplicateKey(h.Text) is { } key && (!newestDocument.TryGetValue(key, out var id) || h.DocumentId > id))
                newestDocument[key] = h.DocumentId;

        return hits.Where(h => DuplicateKey(h.Text) is not { } key || newestDocument[key] == h.DocumentId).ToList();
    }

    private const int MinDuplicateLength = 40;

    private static string? DuplicateKey(string text)
    {
        var key = string.Concat(TextNormalizer.RemoveDiacritics(text).ToLowerInvariant().Where(char.IsLetterOrDigit));
        return key.Length >= MinDuplicateLength ? key : null;
    }

    /// <summary>Giữ thứ tự xếp hạng nhưng mỗi tài liệu tối đa <paramref name="cap"/> đoạn.</summary>
    private static List<ChunkHit> LimitPerDocument(List<ChunkHit> hits, int cap)
    {
        var perDocument = new Dictionary<long, int>();
        return hits.Where(h => perDocument.GetValueOrDefault(h.DocumentId) < cap
            && (perDocument[h.DocumentId] = perDocument.GetValueOrDefault(h.DocumentId) + 1) > 0).ToList();
    }

    /// <summary>Điểm của danh sách ngữ nghĩa là cosine; của danh sách từ khoá là tỉ lệ từ khớp (đã sắp giảm dần).</summary>
    private static bool IsStrongEvidence(IReadOnlyList<ChunkHit> keyword, IReadOnlyList<ChunkHit> semantic, int termCount)
    {
        if (semantic.Count > 0 && semantic[0].Score >= SearchPolicy.StrongSemanticScore) return true;
        return keyword.Count > 0
            && keyword[0].Score >= SearchPolicy.StrongKeywordCoverage
            && keyword[0].Score * termCount >= SearchPolicy.StrongKeywordMinTerms - 0.5;
    }

    private async Task<IReadOnlyList<ChunkHit>> SemanticAsync(string query,
        IReadOnlyCollection<string> principals, SearchFilter filter, CancellationToken ct)
    {
        // Model embedding lỗi/chưa chạy thì vẫn trả kết quả từ khoá thay vì làm hỏng cả tìm kiếm.
        var embedded = await embedder.EmbedAsync([query], ct);
        if (!embedded.IsSuccess || embedded.Value is not { Count: 1 } vectors) return [];

        return await chunkSearch.VectorSearchAsync(principals, vectors[0], filter,
            SearchPolicy.CandidatesPerSource, SearchPolicy.MinSemanticScore, ct);
    }
}
