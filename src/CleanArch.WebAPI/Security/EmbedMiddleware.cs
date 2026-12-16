using System.Text.RegularExpressions;
using CleanArch.Application.UseCases.Embed;
using MediatR;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// Chặn nhúng khung (iframe) mặc định; riêng trang <c>/embed?t={mã tenant}</c> chỉ cho các origin tenant đó đã đăng ký.
/// Đặt TRƯỚC UseStaticFiles để áp cho cả index.html do fallback trả về.
/// </summary>
public class EmbedFrameMiddleware(RequestDelegate next)
{
    public const string EmbedPath = "/embed";
    public const string TenantQuery = "t";

    public async Task InvokeAsync(HttpContext context, ISender sender)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api"))
        {
            var ancestors = path.Equals(EmbedPath, StringComparison.OrdinalIgnoreCase) || path.Equals(EmbedPath + "/", StringComparison.OrdinalIgnoreCase)
                ? await AllowedOriginsAsync(context, sender)
                : [];
            // Origin đã chuẩn hoá (scheme://host[:port]) nên an toàn để ghép vào header.
            context.Response.Headers.ContentSecurityPolicy = $"frame-ancestors {(ancestors.Count > 0 ? string.Join(' ', ancestors) : "'none'")}";
            if (ancestors.Count == 0) context.Response.Headers.XFrameOptions = "DENY";
        }
        await next(context);
    }

    private static async Task<IReadOnlyList<string>> AllowedOriginsAsync(HttpContext context, ISender sender) =>
        context.Request.Query[TenantQuery].ToString() is { Length: > 0 } code
            ? await sender.Send(new GetEmbedFrameAncestorsQuery(code), context.RequestAborted)
            : [];
}

/// <summary>
/// Token widget nhúng (scope=embed) nằm trong trình duyệt của người dùng nên bị giới hạn: chỉ hỏi đáp, tìm kiếm, phiên chat
/// của chính họ và mở tệp tài liệu được trích dẫn. Mọi API còn lại trả 403.
/// </summary>
public partial class EmbedScopeMiddleware(RequestDelegate next)
{
    [GeneratedRegex(@"^/api/(ask|search|chats)(/|$)|^/api/documents/tree/?$|^/api/documents/\d+/file/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Allowed();

    public async Task InvokeAsync(HttpContext context)
    {
        var isEmbed = context.User.HasClaim(KvClaims.Scope, KvClaims.EmbedScope);
        if (isEmbed && !Allowed().IsMatch(context.Request.Path.Value ?? ""))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "Token widget không được dùng cho API này." });
            return;
        }
        await next(context);
    }
}
