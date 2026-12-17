using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Documents.DTOs;

public record DocumentDto(
    long Id, string Title, string MimeType, long FileSize, DocumentStatus Status, int Version, bool IsCurrent,
    int ChunkCount, int LowConfidenceChunkCount, string? Error, long ConnectorId = 0, string? ExternalId = null);
