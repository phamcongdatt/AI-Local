namespace CleanArch.Application.UseCases.Connectors.DTOs;

public record ConnectorRunDto(
    long Id, DateTime StartedAt, DateTime FinishedAt, int Scanned, int Ingested, int Skipped, int Failed, string? Error);
