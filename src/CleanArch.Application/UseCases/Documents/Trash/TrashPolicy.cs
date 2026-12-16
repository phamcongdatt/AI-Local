using CleanArch.Application.Interfaces;

namespace CleanArch.Application.UseCases.Documents.Trash;

public static class TrashPolicy
{
    /// <summary>Số ngày tài liệu nằm trong thùng rác trước khi bị xoá vĩnh viễn nếu không ai khôi phục.</summary>
    public const int RetentionDays = 30;

    /// <summary>Principal của người có quyền duyệt xoá, xem thùng rác và khôi phục (ngoài quản trị viên).</summary>
    public const string ApproverPrincipal = "role:doc-approver";

    public static bool CanApprove(CallerIdentity caller) =>
        caller.IsAdmin || caller.Principals.Contains(ApproverPrincipal, StringComparer.OrdinalIgnoreCase);
}

public static class TrashErrors
{
    public const string NotFound = "Không tìm thấy tài liệu.";
    public const string Forbidden = "Bạn không có quyền duyệt hay khôi phục tài liệu trong thùng rác.";
    public const string NotCurrent = "Chỉ yêu cầu xoá được phiên bản hiện hành của tài liệu.";
    public const string AlreadyRequested = "Tài liệu này đã có yêu cầu xoá đang chờ duyệt.";
    public const string NoRequest = "Tài liệu này không có yêu cầu xoá nào đang chờ duyệt.";
    public const string SelfApproval = "Bạn không thể tự duyệt yêu cầu xoá do chính mình gửi.";
    public const string NameTaken = "Đã có tài liệu cùng tên được tải lên sau khi xoá; hãy đưa tài liệu đó vào thùng rác hoặc đổi tên rồi khôi phục lại.";
}
