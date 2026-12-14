namespace CleanArch.WebAPI.Models.Requests.Search;

public class SearchRequest
{
    public required string Query { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public long? ConnectorId { get; set; }
    public string? MimeType { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}
