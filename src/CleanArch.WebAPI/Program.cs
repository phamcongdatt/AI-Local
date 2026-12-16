using CleanArch.Application;
using CleanArch.Infrastructure;
using System.Text;
using CleanArch.Application.Security;
using CleanArch.Infrastructure.Persistence;
using CleanArch.WebAPI.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Http.Features;
using Serilog;

// Nạp file .env (nếu có) vào biến môi trường trước khi dựng cấu hình. Biến môi trường thật luôn ưu tiên hơn .env.
DotNetEnv.Env.NoClobber().TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration));

// Giới hạn kích thước upload (MB), mặc định 50.
var maxUploadBytes = builder.Configuration.GetValue("Upload:MaxFileSizeMb", 50) * 1024L * 1024L;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxUploadBytes);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = maxUploadBytes);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddPolicy("Frontend", p =>
    p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

// Add services to the container.

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CleanArch.Application.Interfaces.IPrincipalResolver, ClaimsPrincipalResolver>();
builder.Services.AddScoped<CleanArch.Application.Interfaces.ITenantContext, HttpTenantContext>();

// Xác thực: JWT Bearer (người dùng/SSO) hoặc danh tính ký HMAC (hệ thống ngoài gọi hộ người dùng).
builder.Services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.SectionName)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
builder.Services.AddSingleton<JwtTokenIssuer>();
builder.Services.AddSingleton(sp =>
{
    var signed = sp.GetRequiredService<IOptions<AuthOptions>>().Value.SignedIdentity;
    return new SignedIdentityVerifier(signed.Secrets, TimeSpan.FromSeconds(signed.MaxSkewSeconds), sp.GetRequiredService<TimeProvider>());
});
builder.Services.AddAuthentication(AuthSchemes.Bearer)
    .AddJwtBearer(AuthSchemes.Bearer, _ => { })
    .AddScheme<AuthenticationSchemeOptions, SignedIdentityAuthenticationHandler>(AuthSchemes.Signed, _ => { });
builder.Services.AddOptions<JwtBearerOptions>(AuthSchemes.Bearer).Configure<IOptions<AuthOptions>>((o, auth) =>
{
    var jwt = auth.Value.Jwt;
    o.MapInboundClaims = false; // giữ nguyên tên claim "sub", "role", "principal"
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromMinutes(1),
        NameClaimType = "sub",
        RoleClaimType = "role"
    };
});
builder.Services.AddAuthorizationBuilder().AddPolicy(AuthPolicies.Admin, p =>
    p.AddAuthenticationSchemes(AuthSchemes.Bearer).RequireRole(KvClaims.AdminRole))
    .AddPolicy(AuthPolicies.SuperAdmin, p =>
        p.AddAuthenticationSchemes(AuthSchemes.Bearer).RequireRole(KvClaims.SuperAdminRole));
builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

await app.Services.MigrateDatabaseAsync();

app.UseSerilogRequestLogging();
app.UseMiddleware<CleanArch.WebAPI.ExceptionMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Development chạy http qua proxy của Angular: chuyển hướng HTTPS làm trình duyệt bỏ header Authorization (401).
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// Phục vụ giao diện Angular đã build vào wwwroot (xem web/angular.json). Không có wwwroot thì chỉ chạy API.
app.UseMiddleware<EmbedFrameMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseCors("Frontend");

app.UseMiddleware<AuthProblemMiddleware>();
app.UseAuthentication();
app.UseMiddleware<EmbedScopeMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

// Route phía client của Angular (F5 tại /documents...) trả index.html; đường dẫn API/health không bao giờ rơi vào đây.
// Đường dẫn có dấu chấm (main-*.js, styles-*.css...) là file tĩnh: nếu fallback khớp trước thì UseStaticFiles bị bỏ qua
// (endpoint đã khớp) và trình duyệt nhận index.html thay cho file, giao diện trắng trang.
app.MapFallbackToFile("{*path:regex(^(?!api/|health|openapi)[^.]*$)}", "index.html");

app.Run();
