namespace CleanArch.Application.UseCases.Search;

/// <summary>Gộp nhiều danh sách xếp hạng: điểm = tổng trọng số/(k + hạng) qua các danh sách (hạng tính từ 1).</summary>
public static class ReciprocalRankFusion
{
    /// <param name="weights">Trọng số theo thứ tự danh sách; null thì mọi danh sách ngang nhau.</param>
    public static IReadOnlyList<(long Id, double Score)> Fuse(
        IEnumerable<IReadOnlyList<long>> rankings, int k = SearchPolicy.RrfK, IReadOnlyList<double>? weights = null)
    {
        var scores = new Dictionary<long, double>();
        foreach (var (index, ranking) in rankings.Index())
        {
            var weight = weights?[index] ?? 1.0;
            for (var i = 0; i < ranking.Count; i++)
                scores[ranking[i]] = scores.GetValueOrDefault(ranking[i]) + weight / (k + i + 1);
        }

        return scores.OrderByDescending(x => x.Value).ThenBy(x => x.Key)
            .Select(x => (x.Key, x.Value)).ToList();
    }
}
