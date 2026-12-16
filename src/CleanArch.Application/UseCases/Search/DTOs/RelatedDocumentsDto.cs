namespace CleanArch.Application.UseCases.Search.DTOs;

/// <param name="Keywords">Từ khoá rút từ file đã dùng để tìm, để người dùng hiểu vì sao ra kết quả này.</param>
public record RelatedDocumentsDto(string FileName, IReadOnlyList<string> Keywords, IReadOnlyList<SearchHitDto> Items);
