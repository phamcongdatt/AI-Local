namespace CleanArch.Application.UseCases.Ask;

/// <summary>
/// Cấu hình tự sửa khi tìm tài liệu lần đầu yếu: viết lại truy vấn rồi tìm lại. Mỗi vòng thêm tốn một lần gọi model,
/// nên giới hạn số vòng và tổng thời gian; <see cref="Enabled"/> = false để tắt nhanh.
/// </summary>
public class AskRetryPolicy
{
    public const string ConfigSection = "Ask:Retry";

    public bool Enabled { get; init; } = true;

    /// <summary>Số vòng viết lại và tìm lại tối đa sau lần tìm đầu.</summary>
    public int MaxExtraRounds { get; init; } = 1;

    /// <summary>Tổng thời gian tối đa cho mọi vòng thêm; hết hạn thì dùng kết quả đang có.</summary>
    public TimeSpan Budget { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Câu hỏi cần ít nhất ngần này từ khoá cụ thể mới đáng tìm lại; câu quá ngắn thường là xã giao hoặc ngoài lề.</summary>
    public int MinTermsToRetry { get; init; } = 2;

    /// <summary>Bật tách câu hỏi nhiều ý thành câu con (cần <see cref="Enabled"/> cũng bật). Tốn thêm một lần gọi model cho câu có dấu hiệu nhiều ý.</summary>
    public bool DecomposeEnabled { get; init; } = true;

    /// <summary>Số câu con tối đa khi tách.</summary>
    public int MaxSubQuestions { get; init; } = 3;

    /// <summary>Số đoạn đưa vào prompt khi đã tách (nhiều hơn câu thường để mỗi ý có đoạn riêng).</summary>
    public int DecomposedContextChunks { get; init; } = 5;

    /// <summary>Số đoạn lấy cho mỗi câu con trước khi gộp.</summary>
    public int ChunksPerSubQuestion { get; init; } = 2;

    /// <summary>
    /// Bật vòng agent nhẹ: sau khi tìm, model tự đánh giá đủ chưa; thiếu thì nêu câu cần tìm thêm (cần <see cref="Enabled"/> cũng bật).
    /// Mỗi vòng tốn một lần gọi model nên mặc định tắt.
    /// </summary>
    public bool AgentEnabled { get; init; }

    /// <summary>Số vòng đánh giá và tìm thêm tối đa.</summary>
    public int AgentMaxSteps { get; init; } = 3;
}
