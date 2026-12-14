namespace CleanArch.Application.Interfaces;

/// <summary>Một đoạn tìm thấy. <paramref name="Score"/> chỉ so sánh được trong cùng một danh sách kết quả.</summary>
public record ChunkHit(
    long ChunkId, long DocumentId, string DocumentTitle, int? PageNumber, int Ordinal, string Text, double Score);
