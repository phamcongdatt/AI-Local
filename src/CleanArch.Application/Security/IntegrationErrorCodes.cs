namespace CleanArch.Application.Security;

/// <summary>Mã lỗi ổn định để hệ thống ngoài tự chẩn đoán kết nối; không mã nào tiết lộ khoá hay tenant nào tồn tại.</summary>
public static class IntegrationErrorCodes
{
    public const string MissingCredentials = "missing_credentials";
    public const string InvalidTimestamp = "invalid_timestamp";
    public const string TimestampSkew = "timestamp_skew";

    /// <summary>Gộp chung sai keyId, sai secret, sai chữ ký và sai API key connector.</summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Dùng khoá HMAC (hoặc API key connector) cho API chỉ dành cho quản trị Vault.</summary>
    public const string WrongCredentialType = "wrong_credential_type";
}
