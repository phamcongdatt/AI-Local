using System.ComponentModel.DataAnnotations;

namespace CleanArch.Infrastructure.Options;

public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Thư mục gốc kho file gốc (dùng ở KV-011).</summary>
    [Required]
    public string RootPath { get; set; } = "data/files";
}
