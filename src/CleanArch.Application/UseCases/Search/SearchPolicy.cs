namespace CleanArch.Application.UseCases.Search;

public static class SearchPolicy
{
    /// <summary>Hằng số k của Reciprocal Rank Fusion (giá trị phổ biến trong tài liệu gốc).</summary>
    public const int RrfK = 60;

    /// <summary>Số ứng viên lấy từ mỗi nguồn (từ khoá, ngữ nghĩa) trước khi gộp.</summary>
    public const int CandidatesPerSource = 50;

    public const int MaxResultWindow = 200;

    /// <summary>Cosine tối thiểu để một đoạn được coi là liên quan. Giá trị khởi điểm, cần hiệu chỉnh bằng bộ câu hỏi mẫu (KV-070).</summary>
    public const float MinSemanticScore = 0.3f;

    /// <summary>
    /// Cosine từ mức này trở lên được coi là bằng chứng mạnh câu hỏi nhắm vào tài liệu. Cố ý đặt cao: không đạt thì chỉ mất
    /// một lần phân loại bằng model như trước, không làm sai kết quả. Cần hiệu chỉnh bằng bộ câu hỏi mẫu (KV-070).
    /// </summary>
    public const float StrongSemanticScore = 0.6f;

    /// <summary>Bằng chứng mạnh theo từ khoá: một đoạn khớp ít nhất ngần này từ và đủ tỉ lệ so với số từ của câu hỏi.</summary>
    public const int StrongKeywordMinTerms = 2;
    public const double StrongKeywordCoverage = 0.6;

    /// <summary>Tối đa số đoạn của cùng một tài liệu đưa vào prompt RAG, để câu hỏi chung (vd "lương") lấy được nhiều tài liệu liên quan.</summary>
    public const int AskMaxChunksPerDocument = 3;

    /// <summary>Số đoạn đưa vào prompt RAG.</summary>
    public const int AskContextChunks = 3;

    /// <summary>Trọng số của tìm từ khoá so với tìm theo nghĩa khi hỏi đáp.</summary>
    public const double AskKeywordWeight = 0.3;
}
