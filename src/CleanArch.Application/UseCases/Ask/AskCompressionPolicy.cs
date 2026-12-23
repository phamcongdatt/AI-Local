namespace CleanArch.Application.UseCases.Ask;

/// <summary>Rút gọn đoạn trích trước khi đưa cho model, để model đọc ít chữ hơn. Mặc định tắt.</summary>
public class AskCompressionPolicy
{
    public const string ConfigSection = "Ask:Compression";

    public bool Enabled { get; init; }

    /// <summary>Đoạn ngắn hơn số ký tự này thì giữ nguyên.</summary>
    public int MinChunkLength { get; init; } = 400;

    /// <summary>Tỷ lệ độ dài cần giữ lại của mỗi đoạn.</summary>
    public double KeepRatio { get; init; } = 0.5;
}
