using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Folders.DTOs;

/// <param name="Acl">Quyền xem đặt ở thư mục này; chỉ quản trị mới được điền, người thường nhận danh sách rỗng.</param>
public record LibraryFolderDto(long Id, long? ParentId, string Name, FolderKind Kind, IReadOnlyList<string> Acl);

/// <param name="FolderId">null = chưa phân loại.</param>
public record LibraryDocumentDto(long Id, string Title, DocumentStatus Status, int Version, long? FolderId,
    long ConnectorId = 0, string? ExternalId = null);

public record LibraryTreeDto(IReadOnlyList<LibraryFolderDto> Folders, IReadOnlyList<LibraryDocumentDto> Documents, bool Truncated);

public record DocumentAclEntryDto(string Principal, AclSource Source);

public record ShareResultDto(long DocumentId, int Changed);
