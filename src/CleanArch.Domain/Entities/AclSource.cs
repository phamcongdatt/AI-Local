namespace CleanArch.Domain.Entities;

/// <summary>
/// Nguồn gốc của một dòng ACL; đồng bộ lại từ connector chỉ ghi đè phần Connector, giữ phần Manual.
/// Share là quyền xem được chia sẻ thêm; Folder là quyền kế thừa từ kho/thư mục chứa tài liệu (tự tính lại khi đổi ACL thư mục).
/// </summary>
public enum AclSource
{
    Manual = 0,
    Connector = 1,
    Share = 2,
    Folder = 3
}
