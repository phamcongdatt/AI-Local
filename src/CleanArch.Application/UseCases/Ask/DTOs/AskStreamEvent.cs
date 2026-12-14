namespace CleanArch.Application.UseCases.Ask.DTOs;

/// <summary>Sự kiện của luồng SSE: <c>session</c> (chỉ khi phiên vừa được tạo: SessionId và Text = tên phiên), <c>rewrite</c> (chỉ khi câu nối tiếp được viết lại thành câu độc lập: Text = câu đó), <c>mode</c> (chỉ khi là trò chuyện xã giao: Text = "chat"), <c>sources</c> (một lần, đầu tiên), <c>token</c> (nhiều lần), <c>cited</c> (chỉ số nguồn thực sự được trích, nếu có), <c>done</c> hoặc <c>error</c>.</summary>
public record AskStreamEvent(string Type, string? Text = null, IReadOnlyList<AskSourceDto>? Sources = null, IReadOnlyList<int>? Cited = null, long? SessionId = null)
{
    public static AskStreamEvent OfSources(IReadOnlyList<AskSourceDto> sources) => new("sources", Sources: sources);
    public static AskStreamEvent OfSession(long sessionId, string title) => new("session", title, SessionId: sessionId);
    public static AskStreamEvent OfRewrite(string standaloneQuestion) => new("rewrite", standaloneQuestion);
    public static AskStreamEvent OfMode(string mode) => new("mode", mode);
    public static AskStreamEvent OfToken(string text) => new("token", text);
    public static AskStreamEvent OfCited(IReadOnlyList<int> cited) => new("cited", Cited: cited);
    public static AskStreamEvent OfError(string message) => new("error", message);
    public static AskStreamEvent Done { get; } = new("done");
}
