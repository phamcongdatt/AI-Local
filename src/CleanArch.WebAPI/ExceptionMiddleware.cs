using FluentValidation;

namespace CleanArch.WebAPI;

public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (ValidationException ex)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            await ctx.Response.WriteAsJsonAsync(new
            {
                errors = ex.Errors.Select(e => new { e.PropertyName, e.ErrorMessage })
            });
        }
        catch (BadHttpRequestException ex)
        {
            // Ví dụ 413 khi request vượt giới hạn upload.
            ctx.Response.StatusCode = ex.StatusCode;
            await ctx.Response.WriteAsJsonAsync(new { error = "Yêu cầu không hợp lệ hoặc vượt giới hạn kích thước." });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi không xử lý");
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await ctx.Response.WriteAsJsonAsync(new { error = "Lỗi hệ thống." });
        }
    }
}
