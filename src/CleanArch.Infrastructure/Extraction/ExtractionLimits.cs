namespace CleanArch.Infrastructure.Extraction;

internal static class ExtractionLimits
{
    /// <summary>Số trang/sheet tối đa mỗi file, tránh file khổng lồ làm cạn bộ nhớ.</summary>
    public const int MaxPages = 2000;

    /// <summary>Trang PDF có ít hơn số ký tự này (sau khi bỏ khoảng trắng) coi là không có text layer.</summary>
    public const int MinTextCharsPerPage = 20;

    /// <summary>Số dòng tối đa mỗi sheet Excel.</summary>
    public const int MaxRowsPerSheet = 50_000;
}
