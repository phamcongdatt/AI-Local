namespace CleanArch.Application.Common;

/// <summary>
/// Mở rộng principal theo cây cha–con và kiểm tra cây hợp lệ. Có hai chiều kế thừa:
/// nhóm thường đi lên (thành viên con có quyền của cha); phòng ban (<see cref="OrgKind"/>) đi xuống
/// (thành viên phòng cha có quyền của mọi phòng con, phòng con và phòng ngang cấp không thấy phòng cha).
/// </summary>
public static class PrincipalHierarchy
{
    /// <summary>Độ sâu tối đa khi đi trên cây, chặn cây quá sâu.</summary>
    public const int MaxDepth = 10;

    /// <summary>Số principal tối đa sau khi mở rộng, chặn bùng nổ do cây bất thường.</summary>
    public const int MaxExpanded = 1000;

    /// <summary>Loại principal là phòng ban/đơn vị tổ chức (<c>dept:ke-toan</c>): quyền đi xuống thay vì đi lên.</summary>
    public const string OrgKind = "dept";

    public static bool IsOrg(string principal) => principal.StartsWith(OrgKind + ":", StringComparison.Ordinal);

    /// <summary>Cạnh phòng ban chỉ khi cả con lẫn cha đều là phòng ban.</summary>
    private static bool IsOrgEdge((string Child, string Parent) e) => IsOrg(e.Child) && IsOrg(e.Parent);

    /// <summary>
    /// Principal gốc + principal kế thừa: nhóm thường thêm tổ tiên (đi lên), phòng ban thêm hậu duệ (đi xuống).
    /// An toàn với vòng lặp.
    /// </summary>
    public static IReadOnlyList<string> Expand(IEnumerable<string> principals, IEnumerable<(string Child, string Parent)> edges)
    {
        var all = edges.ToList();
        var parentsOf = all.Where(e => !IsOrgEdge(e)).ToLookup(e => e.Child, e => e.Parent);
        var childrenOf = all.Where(IsOrgEdge).ToLookup(e => e.Parent, e => e.Child);

        var result = new HashSet<string>(principals);
        var frontier = result.ToList();

        for (var depth = 0; depth < MaxDepth && frontier.Count > 0 && result.Count < MaxExpanded; depth++)
        {
            var next = new List<string>();
            foreach (var inherited in frontier.SelectMany(p => parentsOf[p].Concat(childrenOf[p])))
                if (result.Add(inherited)) next.Add(inherited);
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
