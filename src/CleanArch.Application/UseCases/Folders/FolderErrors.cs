namespace CleanArch.Application.UseCases.Folders;

public static class FolderErrors
{
    public const string NotFound = "Không tìm thấy thư mục.";
    public const string DocumentNotFound = "Không tìm thấy tài liệu.";
    public const string Exists = "Đã có thư mục cùng tên ở vị trí này.";
    public const string TooDeep = "Thư mục lồng quá sâu.";
    public const string TooMany = "Số kho và thư mục của tenant đã đạt giới hạn.";
    public const string ConfirmEveryone = "Gán quyền cho mọi người (all:tenant) cần xác nhận rõ (confirmEveryone = true).";
    public const string InvalidName = "Tên kho/thư mục không hợp lệ.";
    public const string UnknownConnector = "Nguồn nạp không tồn tại hoặc đã bị tắt.";
}
