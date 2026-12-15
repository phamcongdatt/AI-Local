using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Chats;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Search;
using MediatR;

namespace CleanArch.UnitTests.Chats;

/// <summary>Nhớ ngữ cảnh trong phiên: câu nối tiếp được viết lại thành câu độc lập trước khi tìm tài liệu.</summary>
public class ConversationMemoryTests
{
    private static readonly string[] P = ["group:ke-toan"];

    /// <summary>Phân biệt 3 loại lời gọi theo system prompt: phân loại, viết lại câu hỏi, trả lời RAG/trò chuyện.</summary>
    private sealed class RoutingChat(string rewrite, bool rewriteFails = false) : IChatModel
    {
        public List<string> RewritePrompts { get; } = [];
        public List<IReadOnlyList<ChatTurn>> StreamCalls { get; } = [];

        public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
        {
            var system = messages[0].Content;
            if (system.Contains("Phân loại")) return Task.FromResult(Result<string>.Success("DOCS"));
            RewritePrompts.Add(string.Join("\n", messages.Select(m => m.Content)));
            return Task.FromResult(rewriteFails ? Result<string>.Failure("lỗi") : Result<string>.Success(rewrite));
        }

        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            StreamCalls.Add(messages);
            await Task.Yield();
            yield return "Là";
            yield return " 20 [1]";
        }
    }

    private sealed class StreamSender(AskStreamQueryHandler inner) : ISender
    {
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken ct = default) =>
            (IAsyncEnumerable<TResponse>)inner.Handle((AskStreamQuery)request, ct);

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<TResponse> Send<TRequest, TResponse>(TRequest request, CancellationToken ct = default) where TRequest : IRequest<TResponse> => throw new NotSupportedException();
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default) => throw new NotSupportedException();
        public Task Send<TRequest>(TRequest request, CancellationToken ct = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static ChatAskStreamQueryHandler Handler(SearchHarness h, IChatModel chat) =>
        new(new StreamSender(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit())),
            new EfRepository<ChatSession>(h.Ctx), new EfRepository<ChatMessage>(h.Ctx), new UnitOfWork(h.Ctx), TimeProvider.System);

    private static async Task<List<AskStreamEvent>> Ask(ChatAskStreamQueryHandler handler, string question, long? sessionId = null)
    {
        var list = new List<AskStreamEvent>();
        await foreach (var e in handler.Handle(new ChatAskStreamQuery(question, P, null, "an", sessionId), default)) list.Add(e);
        return list;
    }

    private static async Task<SearchHarness> HarnessWithDoc()
    {
        var h = new SearchHarness();
        await h.AddDocument("Bảng lương", P, ("lương tháng 11 phòng IT là 20 triệu", [1, 0, 0]));
        return h;
    }

    [Fact]
    public async Task FirstQuestion_HasNoHistory_AndIsNotRewritten()
    {
        using var h = await HarnessWithDoc();
        var chat = new RoutingChat("không dùng");

        var events = await Ask(Handler(h, chat), "lương tháng 10 phòng IT");

        Assert.Empty(chat.RewritePrompts);
        Assert.DoesNotContain(events, e => e.Type == "rewrite");
    }

    [Fact]
    public async Task FollowUp_IsRewritten_AndRagPromptUsesStandaloneQuestion()
    {
        using var h = await HarnessWithDoc();
        var chat = new RoutingChat("\"Lương tháng 11 của phòng IT là bao nhiêu?\"");
        var handler = Handler(h, chat);
        var id = (await Ask(handler, "lương tháng 10 phòng IT")).Single(e => e.Type == "session").SessionId!.Value;

        var events = await Ask(handler, "còn tháng 11?", id);

        Assert.Equal("Lương tháng 11 của phòng IT là bao nhiêu?", events.Single(e => e.Type == "rewrite").Text);
        var rewritePrompt = Assert.Single(chat.RewritePrompts);
        Assert.Contains("lương tháng 10 phòng IT", rewritePrompt); // lịch sử có câu hỏi trước
        Assert.Contains("CÂU HỎI MỚI: còn tháng 11?", rewritePrompt);
        var ragPrompt = string.Join("\n", chat.StreamCalls.Last().Select(m => m.Content));
        Assert.Contains("CÂU HỎI: Lương tháng 11 của phòng IT là bao nhiêu?", ragPrompt);
    }

    [Fact]
    public async Task History_DoesNotContainCurrentQuestion_OrCitationMarkers()
    {
        using var h = await HarnessWithDoc();
        var chat = new RoutingChat("Lương tháng 11 phòng IT");
        var handler = Handler(h, chat);
        var id = (await Ask(handler, "lương tháng 10 phòng IT")).Single(e => e.Type == "session").SessionId!.Value;

        await Ask(handler, "còn tháng 11?", id);

        var prompt = chat.RewritePrompts.Single();
        Assert.Equal(1, prompt.Split("còn tháng 11?").Length - 1); // chỉ xuất hiện ở "CÂU HỎI MỚI"
        Assert.DoesNotContain("[1]", prompt);
        Assert.Contains("Trợ lý: Là 20", prompt);
    }

    [Fact]
    public async Task RewriteFails_FallsBackToOriginalQuestion()
    {
        using var h = await HarnessWithDoc();
        var chat = new RoutingChat("x", rewriteFails: true);
        var handler = Handler(h, chat);
        var id = (await Ask(handler, "lương tháng 10 phòng IT")).Single(e => e.Type == "session").SessionId!.Value;

        var events = await Ask(handler, "còn tháng 11?", id);

        Assert.DoesNotContain(events, e => e.Type == "rewrite");
        Assert.Contains("CÂU HỎI: còn tháng 11?", string.Join("\n", chat.StreamCalls.Last().Select(m => m.Content)));
    }

    [Theory]
    [InlineData("Lương tháng 11 phòng IT?\nGiải thích thêm", "Lương tháng 11 phòng IT?")]
    [InlineData("  \"Câu hỏi đủ ý\"  ", "Câu hỏi đủ ý")]
    [InlineData("", "gốc")]
    [InlineData(null, "gốc")]
    public void Parse_TakesFirstLine_OrFallsBack(string? output, string expected) =>
        Assert.Equal(expected, QueryRewritePrompt.Parse(output, "gốc"));

    [Theory]
    [InlineData("Câu hỏi mới không phù hợp với hội thoại đã cho, do đó giữ nguyên câu hỏi từ hội thoại:")]
    [InlineData("Giữ nguyên câu hỏi")]
    [InlineData("Câu hỏi đã viết lại:")]
    public void Parse_ModelExplanation_FallsBackToOriginal(string output) =>
        Assert.Equal("1 + 1 bằng mấy", QueryRewritePrompt.Parse(output, "1 + 1 bằng mấy"));

    [Theory]
    [InlineData("còn tháng 11?", true)]
    [InlineData("Vậy phòng IT thì sao?", true)]
    [InlineData("tháng 11", true)]
    [InlineData("1 + 1 bằng mấy", false)]
    [InlineData("Lương tháng 10 của phòng IT là bao nhiêu?", false)]
    [InlineData("quy trình xin nghỉ phép năm gồm những bước nào", false)]
    public void NeedsRewrite_OnlyForShortOrFollowUpQuestions(string question, bool expected) =>
        Assert.Equal(expected, QueryRewritePrompt.NeedsRewrite(question));

    [Fact]
    public async Task SelfContainedQuestion_WithHistory_IsNotRewritten()
    {
        using var h = await HarnessWithDoc();
        var chat = new RoutingChat("không dùng");
        var handler = Handler(h, chat);
        var id = (await Ask(handler, "lương tháng 10 phòng IT")).Single(e => e.Type == "session").SessionId!.Value;

        var events = await Ask(handler, "1 + 1 bằng mấy", id);

        Assert.Empty(chat.RewritePrompts);
        Assert.DoesNotContain(events, e => e.Type == "rewrite");
        Assert.Contains("CÂU HỎI: 1 + 1 bằng mấy", string.Join("\n", chat.StreamCalls.Last().Select(m => m.Content)));
    }

    [Fact]
    public void Clean_RemovesCitations_AndTruncates()
    {
        Assert.Equal("Là 20 triệu.", ConversationHistory.Clean("Là 20 triệu [1, 2]."));
        Assert.EndsWith("…", ConversationHistory.Clean(new string('a', 2000)));
        Assert.DoesNotContain("[3]", ConversationHistory.Clean("Theo quy chế [3] thì được."));
    }
}
