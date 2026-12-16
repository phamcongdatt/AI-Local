namespace CleanArch.Application.Common;

public static class EmbedOrigin
{
    public const int MaxLength = 300;

    /// <summary>Chỉ nhận origin tuyệt đối http/https, không đường dẫn/query, không ký tự đại diện (chống cho nhúng quá rộng).</summary>
    public static bool TryNormalize(string? value, out string origin)
    {
        origin = "";
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Contains('*')) return false;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("http" or "https")) return false;
        if (uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0) return false;

        origin = uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        return true;
    }
}
