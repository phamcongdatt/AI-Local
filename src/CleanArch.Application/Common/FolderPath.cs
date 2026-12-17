namespace CleanArch.Application.Common;

/// <summary>Đường dẫn dạng <c>Kho/Thư mục/Thư mục con</c>: đoạn đầu là kho, các đoạn sau là thư mục lồng nhau.</summary>
public static class FolderPath
{
    public const int MaxDepth = 10;
    public const int MaxNameLength = 200;
    public const int MaxPathLength = 1000;

    public static bool TryParse(string? path, out IReadOnlyList<string> segments, out string? error)
    {
        segments = [];
        error = null;
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (path.Length > MaxPathLength)
        {
            error = $"Đường dẫn dài tối đa {MaxPathLength} ký tự.";
            return false;
        }

        var parts = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > MaxDepth)
        {
            error = $"Đường dẫn sâu tối đa {MaxDepth} cấp (kho tính là cấp 1).";
            return false;
        }
        if (parts.Any(p => p.Length > MaxNameLength || p is "." or ".." || p.Any(char.IsControl)))
        {
            error = $"Tên kho/thư mục tối đa {MaxNameLength} ký tự, không chứa ký tự điều khiển và không được là \".\" hay \"..\".";
            return false;
        }

        segments = parts;
        return true;
    }

    public static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && TryParse(name, out var s, out _) && s.Count == 1
        && !name.Contains('/') && !name.Contains('\\');
}
