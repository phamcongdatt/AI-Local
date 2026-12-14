namespace CleanArch.Domain.Entities;

/// <summary>Nguồn gốc của một dòng ACL; đồng bộ lại từ connector chỉ ghi đè phần Connector, giữ phần Manual.</summary>
public enum AclSource
{
    Manual = 0,
    Connector = 1
}
