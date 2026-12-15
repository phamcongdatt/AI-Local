namespace CleanArch.Application.Common;

/// <summary>Mở rộng principal theo cây cha–con (con thuộc cha) và kiểm tra cây hợp lệ.</summary>
public static class PrincipalHierarchy
{
    /// <summary>Độ sâu tối đa khi đi lên cây, chặn cây quá sâu.</summary>
    public const int MaxDepth = 10;

    /// <summary>Số principal tối đa sau khi mở rộng, chặn bùng nổ do cây bất thường.</summary>
    public const int MaxExpanded = 1000;

    /// <summary>Principal gốc + toàn bộ tổ tiên (đi lên theo cạnh con → cha). An toàn với vòng lặp.</summary>
    public static IReadOnlyList<string> Expand(IEnumerable<string> principals, IEnumerable<(string Child, string Parent)> edges)
    {
        var parentsOf = edges.ToLookup(e => e.Child, e => e.Parent);
        var result = new HashSet<string>(principals);
        var frontier = result.ToList();

        for (var depth = 0; depth < MaxDepth && frontier.Count > 0 && result.Count < MaxExpanded; depth++)
        {
            var next = new List<string>();
            foreach (var parent in frontier.SelectMany(p => parentsOf[p]))
                if (result.Add(parent)) next.Add(parent);
            frontier = next;
        }
        return result.ToList();
    }

    /// <summary>true nếu tập cạnh có vòng (A → B → … → A), khi đó "quyền cha" không còn ý nghĩa.</summary>
    public static bool HasCycle(IEnumerable<(string Child, string Parent)> edges)
    {
        var graph = edges.ToLookup(e => e.Child, e => e.Parent);
        var state = new Dictionary<string, int>(); // 1 = đang duyệt, 2 = xong

        bool Visit(string node)
        {
            if (state.TryGetValue(node, out var s)) return s == 1;
            state[node] = 1;
            foreach (var parent in graph[node])
                if (Visit(parent)) return true;
            state[node] = 2;
            return false;
        }

        return graph.Select(g => g.Key).ToList().Any(Visit);
    }
}
