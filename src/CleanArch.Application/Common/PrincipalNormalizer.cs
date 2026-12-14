using System.Text.RegularExpressions;

namespace CleanArch.Application.Common;

/// <summary>Chuẩn hoá principal về dạng <c>loại:giá-trị</c> chữ thường (BR-ACL-04). Loại hợp lệ: user, group, role.</summary>
public static partial class PrincipalNormalizer
{
    [GeneratedRegex(@"^(user|group|role):\S+$")]
    private static partial Regex ValidFormat();

    public static string Normalize(string principal) => principal.Trim().ToLowerInvariant();

    public static bool IsValid(string? principal) =>
        !string.IsNullOrWhiteSpace(principal) && ValidFormat().IsMatch(Normalize(principal));

    /// <summary>Chuẩn hoá cả tập, bỏ phần tử rỗng/sai định dạng và trùng lặp.</summary>
    public static IReadOnlyList<string> NormalizeAll(IEnumerable<string>? principals) =>
        principals?.Where(IsValid).Select(Normalize).Distinct().ToList() ?? [];
}
