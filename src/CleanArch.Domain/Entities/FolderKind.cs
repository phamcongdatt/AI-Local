namespace CleanArch.Domain.Entities;

/// <summary>Loại kho (thư mục gốc). Chỉ để phân loại hiển thị; quyền xem do ACL của kho và thư mục quyết định.</summary>
public enum FolderKind
{
    Other = 0,
    Department = 1,
    Shared = 2
}
