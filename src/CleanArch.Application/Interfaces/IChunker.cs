namespace CleanArch.Application.Interfaces;

/// <summary>Một đoạn văn bản đã tách, sẵn sàng tạo embedding.</summary>
public record TextChunk(int Ordinal, int? PageNumber, string Text, double? OcrConfidence);

/// <summary>Tách nội dung đã trích thành các đoạn ~500 token, chồng nhẹ, không vượt ranh giới trang.</summary>
public interface IChunker
{
    IReadOnlyList<TextChunk> Chunk(IReadOnlyList<ExtractedPage> pages);
}
