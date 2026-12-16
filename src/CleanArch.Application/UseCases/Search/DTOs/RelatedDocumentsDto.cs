using CleanArch.Application.UseCases.Ask.DTOs;

namespace CleanArch.Application.UseCases.Search.DTOs;

/// <param name="Keywords">Từ khoá rút từ file đã dùng để tìm, để người dùng hiểu vì sao ra kết quả này.</param>
/// <param name="SessionId">Phiên chat đã ghi lượt tìm này (null khi không có người dùng định danh).</param>
/// <param name="Reply">Câu trả lời đã lưu trong chat, có chỉ số [n] trỏ tới <paramref name="Sources"/>.</param>
public record RelatedDocumentsDto(string FileName, IReadOnlyList<string> Keywords, IReadOnlyList<SearchHitDto> Items,
    long? SessionId, string Reply, IReadOnlyList<AskSourceDto> Sources);
