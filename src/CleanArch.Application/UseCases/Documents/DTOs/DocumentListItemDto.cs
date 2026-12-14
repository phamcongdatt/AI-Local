using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Documents.DTOs;

public record DocumentListItemDto(
    long Id, string Title, string MimeType, long FileSize, DocumentStatus Status, int Version,
    long ConnectorId, string? ExternalId, DateTime CreatedAt);

public record DocumentPageDto(int Page, int PageSize, int Total, IReadOnlyList<DocumentListItemDto> Items);
