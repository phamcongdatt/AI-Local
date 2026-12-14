namespace CleanArch.Application.UseCases.Audit.DTOs;

public record AuditLogDto(long Id, DateTime At, string UserKey, string Action, string? Query, string ChunkIds, string DocumentIds);
