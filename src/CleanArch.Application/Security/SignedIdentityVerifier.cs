using System.Security.Cryptography;
using System.Text;
using CleanArch.Application.Common;

namespace CleanArch.Application.Security;

public record SignedIdentity(string UserKey, IReadOnlyList<string> Principals);

/// <summary>
/// Kiểm tra danh tính do hệ thống ngoài gửi kèm chữ ký HMAC-SHA256 (FR-ACL-005c, BR-ACL-05).
/// Chuỗi ký: <c>{timestamp}\n{user}\n{principals}</c>, khoá là secret của <c>keyId</c>. Timestamp (giây Unix) phải
/// nằm trong khoảng lệch cho phép để chống phát lại. Mọi lỗi trả cùng một thông báo, không tiết lộ lý do.
/// </summary>
public class SignedIdentityVerifier(IReadOnlyDictionary<string, string> secretsByKeyId, TimeSpan maxSkew, TimeProvider clock)
{
    private const string Invalid = "Danh tính không hợp lệ.";

    public static string Sign(string secret, long timestamp, string user, string principals)
    {
        var data = Encoding.UTF8.GetBytes($"{timestamp}\n{user}\n{principals}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data));
    }

    public TimeSpan MaxSkew => maxSkew;
    public DateTimeOffset ServerTime => clock.GetUtcNow();

    /// <summary>
    /// Giải thích vì sao request không qua được <see cref="Verify"/>, chỉ dựa trên những gì không cần biết khoá:
    /// thiếu header, timestamp sai định dạng hoặc lệch giờ. Còn lại luôn là <see cref="IntegrationErrorCodes.InvalidCredentials"/>,
    /// nên không lộ keyId nào tồn tại.
    /// </summary>
    public string Diagnose(string? keyId, string? timestamp, string? user, string? signature)
    {
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(timestamp)
            || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(signature))
            return IntegrationErrorCodes.MissingCredentials;
        if (!long.TryParse(timestamp, out var ts)) return IntegrationErrorCodes.InvalidTimestamp;
        return (clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(ts)).Duration() > maxSkew
            ? IntegrationErrorCodes.TimestampSkew
            : IntegrationErrorCodes.InvalidCredentials;
    }

    public Result<SignedIdentity> Verify(string? keyId, string? timestamp, string? user, string? principals, string? signature)
    {
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(signature)
            || !long.TryParse(timestamp, out var ts)
            || !secretsByKeyId.TryGetValue(keyId, out var secret))
            return Result<SignedIdentity>.Failure(Invalid);

        var skew = (clock.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(ts)).Duration();
        if (skew > maxSkew) return Result<SignedIdentity>.Failure(Invalid);

        var expected = Encoding.ASCII.GetBytes(Sign(secret, ts, user, principals ?? ""));
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            return Result<SignedIdentity>.Failure(Invalid);

        var userPrincipal = $"user:{user}";
        var declared = (principals ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!PrincipalNormalizer.IsValid(userPrincipal) || declared.Any(p => !PrincipalNormalizer.IsValid(p)))
            return Result<SignedIdentity>.Failure(Invalid);

        var all = PrincipalNormalizer.NormalizeAll([userPrincipal, .. declared]);
        return Result<SignedIdentity>.Success(new SignedIdentity(PrincipalNormalizer.Normalize(user), all));
    }
}
