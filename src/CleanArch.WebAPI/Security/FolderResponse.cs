using CleanArch.Application.UseCases.Folders;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Security;

public static class FolderResponse
{
    /// <summary>Lỗi của thao tác kho/thư mục/chia sẻ: không thấy → 404, còn lại → 400.</summary>
    public static IActionResult Fail(this ControllerBase c, string? error) =>
        error is FolderErrors.NotFound or FolderErrors.DocumentNotFound
            ? c.NotFound(new { error })
            : c.BadRequest(new { error });
}
