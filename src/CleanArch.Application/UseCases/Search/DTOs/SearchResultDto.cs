namespace CleanArch.Application.UseCases.Search.DTOs;

/// <param name="Total">Số kết quả có trong cửa sổ xếp hạng (tối đa <see cref="SearchPolicy.MaxResultWindow"/>), không phải tổng toàn kho.</param>
public record SearchResultDto(int Page, int PageSize, int Total, IReadOnlyList<SearchHitDto> Items);
