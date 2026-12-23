using System.Text;
using System.Text.RegularExpressions;
using CleanArch.Application.Interfaces;

namespace CleanArch.Application.UseCases.Ask;

/// <summary>
/// Giữ lại trong mỗi đoạn trích: dòng đầu (tiêu đề) và các câu gần nghĩa nhất với câu hỏi kèm câu liền kề.
/// Chỉ đổi phần đưa cho model; nguồn hiển thị cho người dùng vẫn là đoạn gốc.
/// </summary>
public partial class ContextCompressor(IEmbedder embedder, AskCompressionPolicy? policy = null)
{
    private const string Gap = "…";

    private readonly AskCompressionPolicy _policy = policy ?? new();

    [GeneratedRegex(@"(?<=[.!?;。！？])\s+|\n+")]
    private static partial Regex SegmentBreak();

    public async Task<IReadOnlyList<ChunkHit>> CompressAsync(string question, IReadOnlyList<ChunkHit> hits, CancellationToken ct)
    {
        if (!_policy.Enabled) return hits;

        var segments = hits.Select(h => h.Text.Length < _policy.MinChunkLength ? [] : Split(h.Text)).ToList();
        var texts = segments.SelectMany(s => s).ToList();
        if (texts.Count == 0) return hits;

        // Một lần gọi cho cả câu hỏi lẫn mọi câu trong các đoạn.
        var embedded = await embedder.EmbedAsync([question, .. texts], ct);
        if (!embedded.IsSuccess) return hits; // lỗi thì dùng đoạn gốc, không làm hỏng câu trả lời

        var vectors = embedded.Value!;
        var result = new List<ChunkHit>(hits.Count);
        var offset = 1;
        for (var i = 0; i < hits.Count; i++)
        {
            var parts = segments[i];
            if (parts.Length == 0)
            {
                result.Add(hits[i]);
                continue;
            }

            var scores = new double[parts.Length];
            for (var j = 0; j < parts.Length; j++) scores[j] = Cosine(vectors[0], vectors[offset + j]);
            offset += parts.Length;

            var budget = (int)(hits[i].Text.Length * _policy.KeepRatio);
            result.Add(hits[i] with { Text = Select(parts, scores, budget) });
        }
        return result;
    }

    private static string[] Split(string text) =>
        SegmentBreak().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();

    private static string Select(string[] parts, double[] scores, int budget)
    {
        var keep = new SortedSet<int> { 0 };
        var length = parts[0].Length;

        foreach (var best in Enumerable.Range(0, parts.Length).OrderByDescending(i => scores[i]))
        {
            if (length >= budget) break;
            for (var i = Math.Max(0, best - 1); i <= Math.Min(parts.Length - 1, best + 1); i++)
                if (keep.Add(i)) length += parts[i].Length;
        }

        var text = new StringBuilder();
        var previous = -1;
        foreach (var i in keep)
        {
            if (i > previous + 1) text.Append(Gap).Append('\n');
            text.Append(parts[i]).Append('\n');
            previous = i;
        }
        return text.ToString().TrimEnd();
    }

    private static double Cosine(float[] a, float[] b)
    {
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        return normA == 0 || normB == 0 ? 0 : dot / Math.Sqrt(normA * normB);
    }
}
