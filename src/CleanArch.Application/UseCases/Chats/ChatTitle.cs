namespace CleanArch.Application.UseCases.Chats;

public static class ChatTitle
{
    public const int MaxLength = 200;
    private const int AutoLength = 60;

    /// <summary>Tên phiên tự đặt từ câu hỏi đầu tiên: gộp khoảng trắng, cắt gọn.</summary>
    public static string FromQuestion(string question)
    {
        var oneLine = string.Join(' ', question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return oneLine.Length <= AutoLength ? oneLine : oneLine[..AutoLength].TrimEnd() + "…";
    }
}
