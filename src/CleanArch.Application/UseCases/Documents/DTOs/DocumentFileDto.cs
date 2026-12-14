namespace CleanArch.Application.UseCases.Documents.DTOs;

public enum DocumentFileOutcome { Ok, NotFound, Forbidden }

/// <param name="Content">Stream file gốc, chỉ có khi <see cref="Outcome"/> là Ok; người nhận chịu trách nhiệm đóng.</param>
public record DocumentFileDto(DocumentFileOutcome Outcome, Stream? Content = null, string? MimeType = null, string? FileName = null)
{
    public static DocumentFileDto NotFound { get; } = new(DocumentFileOutcome.NotFound);
    public static DocumentFileDto Forbidden { get; } = new(DocumentFileOutcome.Forbidden);
}
