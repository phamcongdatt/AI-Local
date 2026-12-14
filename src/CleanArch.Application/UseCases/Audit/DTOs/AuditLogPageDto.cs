namespace CleanArch.Application.UseCases.Audit.DTOs;

public record AuditLogPageDto(int Page, int PageSize, int Total, IReadOnlyList<AuditLogDto> Items);
