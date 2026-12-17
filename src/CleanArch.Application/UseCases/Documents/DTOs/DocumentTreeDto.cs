using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Documents.DTOs;

/// <summary>Một phòng ban hiện trong cây; <paramref name="ParentPrincipal"/> null nếu là gốc đối với người xem (cha không nhìn thấy được).</summary>
public record DocumentTreeNodeDto(string Principal, string Name, string? ParentPrincipal);

/// <summary>Tài liệu và các phòng ban (đã lọc theo quyền người xem) mà nó thuộc về; rỗng = chưa phân phòng ban.</summary>
public record DocumentTreeItemDto(long Id, string Title, DocumentStatus Status, int Version, IReadOnlyList<string> Departments,
    long ConnectorId = 0, string? ExternalId = null);

public record DocumentTreeDto(IReadOnlyList<DocumentTreeNodeDto> Nodes, IReadOnlyList<DocumentTreeItemDto> Documents, bool Truncated);
