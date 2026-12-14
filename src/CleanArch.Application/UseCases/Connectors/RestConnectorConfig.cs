using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CleanArch.Application.UseCases.Connectors;

/// <summary>
/// ConfigJson của connector loại Rest (FR-CON-003). Chỉ lưu SHA-256 của API key, không lưu key rõ.
/// <c>WebhookUrl</c> bỏ trống thì không gọi webhook cho nguồn này.
/// </summary>
public class RestConnectorConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string? ApiKeyHash { get; set; }
    public string? WebhookUrl { get; set; }

    public static RestConnectorConfig? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<RestConnectorConfig>(json, JsonOptions); }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>SHA-256 dạng hex thường của API key, giá trị cần ghi vào <c>ApiKeyHash</c>.</summary>
    public static string HashApiKey(string apiKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));

    /// <summary>Sinh API key ngẫu nhiên 256 bit; chỉ hiển thị một lần cho người tạo, lưu hash của nó.</summary>
    public static string GenerateApiKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
