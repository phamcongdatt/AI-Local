using CleanArch.Application.Security;
using Microsoft.AspNetCore.Authorization;

namespace CleanArch.WebAPI.Security;

/// <summary>
/// 401 do bước xác thực/phân quyền mặc định có thân rỗng; bổ sung mã lỗi và gợi ý cho client là hệ thống ngoài
/// (request mang X-Api-Key). Client khác (trình duyệt dùng JWT) vẫn nhận 401 như cũ. Mã trạng thái không đổi.
/// </summary>
public class AuthProblemMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SignedIdentityVerifier verifier)
    {
        await next(context);

        var response = context.Response;
        if (response.StatusCode != StatusCodes.Status401Unauthorized || response.HasStarted || response.ContentLength is > 0
            || !context.Request.Headers.ContainsKey(SignedIdentityAuthenticationHandler.KeyIdHeader))
            return;

        var acceptsSigned = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(a => a.AuthenticationSchemes?.Contains(AuthSchemes.Signed) == true) == true;
        var h = context.Request.Headers;
        object body = acceptsSigned
            ? IntegrationProblem.Signed(verifier.Diagnose(h[SignedIdentityAuthenticationHandler.KeyIdHeader], h["X-Timestamp"],
                h["X-Identity-User"], h["X-Signature"]), verifier)
            : IntegrationProblem.WrongType(context.Request.Path.Value ?? "");
        await response.WriteAsJsonAsync(body);
    }
}
