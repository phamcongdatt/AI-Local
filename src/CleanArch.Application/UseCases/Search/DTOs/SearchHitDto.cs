namespace CleanArch.Application.UseCases.Search.DTOs;

public record SearchHitDto(
    long ChunkId, long DocumentId, string DocumentTitle, int? PageNumber, int Ordinal, string Snippet, double Score);
