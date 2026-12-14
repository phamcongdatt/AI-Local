using CleanArch.Domain.Common;

namespace CleanArch.Domain.Entities;

public class DocumentChunk : BaseEntity
{
    public long DocumentId { get; set; }
    public Document? Document { get; set; }

    /// <summary>Thứ tự trong tài liệu, bắt đầu từ 0.</summary>
    public int Ordinal { get; set; }

    /// <summary>Số trang (để trích dẫn); null nếu định dạng không có trang.</summary>
    public int? PageNumber { get; set; }

    public required string Text { get; set; }

    /// <summary>Vector embedding dạng float32 little-endian (1024 chiều = 4096 byte).</summary>
    public required byte[] Embedding { get; set; }

    /// <summary>Độ tin cậy OCR 0..1; null nếu đoạn lấy từ text layer.</summary>
    public double? OcrConfidence { get; set; }
}
