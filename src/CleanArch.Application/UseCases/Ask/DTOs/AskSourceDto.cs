namespace CleanArch.Application.UseCases.Ask.DTOs;

/// <param name="Index">Chỉ số <c>[n]</c> mà câu trả lời dùng để trích dẫn nguồn này.</param>
/// <param name="Snippet">Đoạn nguyên văn trong tài liệu làm căn cứ (đã cắt gọn).</param>
public record AskSourceDto(int Index, long DocumentId, string DocumentTitle, int? PageNumber, int Ordinal, long ChunkId, string Snippet = "");
