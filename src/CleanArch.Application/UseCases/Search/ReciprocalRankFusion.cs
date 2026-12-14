namespace CleanArch.Application.UseCases.Search;

/// <summary>Gộp nhiều danh sách xếp hạng: điểm = tổng 1/(k + hạng) qua các danh sách (hạng tính từ 1).</summary>
public static class ReciprocalRankFusion
{
    public static IReadOnlyList<(long Id, double Score)> Fuse(
        IEnumerable<IReadOnlyList<long>> rankings, int k = SearchPolicy.RrfK)
    {
        var scores = new Dictionary<long, double>();
        foreach (var ranking in rankings)
            for (var i = 0; i < ranking.Count; i++)
                scores[ranking[i]] = scores.GetValueOrDefault(ranking[i]) + 1.0 / (k + i + 1);

        return scores.OrderByDescending(x => x.Value).ThenBy(x => x.Key)
            .Select(x => (x.Key, x.Value)).ToList();
    }
}
