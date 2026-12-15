using System.Text.RegularExpressions;

namespace CleanArch.Application.Common;

/// <summary>Chuẩn hoá principal về dạng <c>loại:giá-trị</c> chữ thường (BR-ACL-04). Loại do hệ thống khách tự đặt (user, group, role, department, org-unit...): chữ thường, bắt đầu bằng chữ cái.</summary>
public static partial class PrincipalNormalizer
{
    [GeneratedRegex(@"^[a-z][a-z0-9_.-]{0,31}:\S+$")]
    private static partial Regex ValidFormat();

    public static string Normalize(string principal) => principal.Trim().ToLowerInvariant();

    public static bool IsValid(string? principal) =>
        !string.IsNullOrWhiteSpace(principal) && ValidFormat().IsMatch(Normalize(principal));

    /// <summary>Chuẩn hoá cả tập, bỏ phần tử rỗng/sai định dạng và trùng lặp.</summary>
    public static IReadOnlyList<string> NormalizeAll(IEnumerable<string>? principals) =>
        principals?.Where(IsValid).Select(Normalize).Distinct().ToList() ?? [];
}
