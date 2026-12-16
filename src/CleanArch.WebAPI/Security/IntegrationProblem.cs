using CleanArch.Application.Security;

namespace CleanArch.WebAPI.Security;

/// <summary>Nội dung lỗi 401 có mã và gợi ý cho hệ thống ngoài. Chỉ chứa chỉ dẫn tĩnh, không tiết lộ khoá hay tenant nào tồn tại.</summary>
public static class IntegrationProblem
{
    public const string CheckHint = "Chạy GET /api/integration/check với cùng khoá để chẩn đoán.";

    public static object Signed(string code, SignedIdentityVerifier verifier) => code switch
    {
        IntegrationErrorCodes.MissingCredentials => new { error = "Danh tính không hợp lệ.", code,
            hint = "Thiếu một trong các header X-Api-Key, X-Timestamp, X-Identity-User, X-Signature." },
        IntegrationErrorCodes.InvalidTimestamp => new { error = "Danh tính không hợp lệ.", code,
            hint = "X-Timestamp phải là số giây Unix (UTC)." },
        IntegrationErrorCodes.TimestampSkew => new { error = "Danh tính không hợp lệ.", code,
            hint = $"Đồng hồ máy chủ của bạn lệch quá {(int)verifier.MaxSkew.TotalSeconds} giây so với Vault; đồng bộ NTP.",
            serverTime = verifier.ServerTime, maxSkewSeconds = (int)verifier.MaxSkew.TotalSeconds },
        _ => new { error = "Danh tính không hợp lệ.", code = IntegrationErrorCodes.InvalidCredentials,
            hint = "Kiểm tra keyId, secret và chuỗi ký {timestamp}\\n{user}\\n{principals}. " + CheckHint }
    };

    public static object Connector() => new
    {
        error = "API key không hợp lệ.", code = IntegrationErrorCodes.InvalidCredentials,
        hint = "Kiểm tra ConnectorId trong đường dẫn và API key của connector Rest (header X-Api-Key). " + CheckHint
    };

    public static object WrongType(string path) => new
    {
        error = "Cần đăng nhập quản trị Vault.", code = IntegrationErrorCodes.WrongCredentialType,
        hint = path.StartsWith("/api/documents", StringComparison.OrdinalIgnoreCase)
            ? "API này dành cho quản trị Vault (JWT). Hệ thống ngoài đẩy tài liệu qua POST /api/connectors/{ConnectorId}/documents với X-Api-Key của connector Rest."
            : "API này chỉ dành cho quản trị Vault (JWT); khoá của hệ thống ngoài không dùng được. " + CheckHint
    };
}
