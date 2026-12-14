    using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

/// <summary>Trò chuyện xã giao: chỉ khi không có căn cứ trong tài liệu, và không bao giờ kèm đoạn trích.</summary>
public class ChatTests
{
    private static readonly string[] P = ["group:ke-toan"];

    /// <summary>Model giả: lần gọi đầu là phân loại, các lần sau là câu trả lời; ghi lại mọi prompt đã nhận.</summary>
    private sealed class ScriptedChat(string classification, string reply, bool classifyFails = false) : IChatModel
    {
        public List<string> Prompts { get; } = [];

        public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
        {
            Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
            var isClassification = messages[0].Content.Contains(ChatPrompt.DocsLabel) && messages[0].Content.Contains("Phân loại");
            if (isClassification)
                return Task.FromResult(classifyFails ? Result<string>.Failure("lỗi") : Result<string>.Success(classification));
            return Task.FromResult(Result<string>.Success(reply));
        }

        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
            foreach (var token in reply.Split(' '))
            {
                await Task.Yield();
                yield return token;
            }
        }
    }

    private static async Task<List<AskStreamEvent>> Collect(IAsyncEnumerable<AskStreamEvent> stream)
    {
        var list = new List<AskStreamEvent>();
        await foreach (var e in stream) list.Add(e);
        return list;
    }

    [Theory]
    [InlineData("CHAT", true)]
    [InlineData("  chat.", true)]
    [InlineData("DOCS", false)]
    [InlineData("không biết", false)]
    [InlineData("", false)]
    public void IsChat_OnlyWhenModelSaysChat(string output, bool expected) =>
        Assert.Equal(expected, ChatPrompt.IsChat(Result<string>.Success(output)));

    [Fact]
    public void IsChat_ClassifierFailure_FallsBackToDocs() =>
        Assert.False(ChatPrompt.IsChat(Result<string>.Failure("lỗi")));

    [Fact]
    public async Task Ask_SmallTalk_WithNoChunks_RepliesWithoutSources()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("CHAT", "Xin chào! Tôi là trợ lý tra cứu tài liệu.");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("bạn là ai", P), default);

        Assert.True(r.IsSuccess);
        Assert.True(r.Value!.IsChat);
        Assert.Equal("Xin chào! Tôi là trợ lý tra cứu tài liệu.", r.Value.Answer);
        Assert.Empty(r.Value.Sources);
    }

    [Fact]
    public async Task Ask_DocsQuestion_WithNoChunks_StillSaysNotFound()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("DOCS", "không dùng tới");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("lương giám đốc", P), default);

        Assert.False(r.Value!.IsChat);
        Assert.Equal(RagPrompt.NotFoundAnswer, r.Value.Answer);
        Assert.Single(chat.Prompts); // chỉ lần phân loại
    }

    [Fact]
    public async Task Ask_ClassifierFails_FallsBackToNotFound()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("CHAT", "không dùng tới", classifyFails: true);

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("chào buổi sáng", P), default);

        Assert.Equal(RagPrompt.NotFoundAnswer, r.Value!.Answer);
        Assert.False(r.Value.IsChat);
    }

    [Fact]
    public async Task Ask_ModelSaysNotFoundDespiteWeakHits_SmallTalkStillGetsChatReply_WithoutChunksInReplyPrompt()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("CHAT", "Chào bạn!");
        // Model RAG nói không tìm thấy: giả lập bằng một model bọc lại ở lần gọi có ĐOẠN TRÍCH.
        var wrapped = new NotFoundForRagChat(chat);

        var r = await new AskQueryHandler(h.Hybrid(WeakEmbedder()), wrapped, h.Audit()).Handle(new AskQuery("chào buổi sáng", P), default);

        Assert.True(r.Value!.IsChat);
        var replyPrompt = chat.Prompts.Last();
        Assert.DoesNotContain("nội dung quy chế kế toán", replyPrompt);
        Assert.DoesNotContain("ĐOẠN TRÍCH", replyPrompt);
    }

    [Fact]
    public async Task Ask_SmallTalk_WithMatchingChunks_IsClassifiedFirst_NoSourcesAndNoChunksInPrompts()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("CHAT", "Chào bạn!");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("hi", P), default);

        Assert.True(r.Value!.IsChat);
        Assert.Empty(r.Value.Sources);
        Assert.All(chat.Prompts, p => Assert.DoesNotContain("nội dung quy chế kế toán", p));
    }

    [Fact]
    public async Task Stream_SmallTalk_WithMatchingChunks_NeverSendsSources()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("CHAT", "Chào bạn");

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskStreamQuery("hi", P), default));

        Assert.Equal("mode", events[0].Type);
        Assert.All(events.Where(e => e.Type == "sources"), e => Assert.Empty(e.Sources!));
    }

    [Fact]
    public async Task Ask_LongQuestion_SkipsClassifier()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("CHAT", "không dùng tới");

        await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery(new string('a', ChatPrompt.SmallTalkMaxLength + 1), P), default);

        Assert.Empty(chat.Prompts);
    }

    /// <summary>Vector truy vấn lệch khỏi vector đoạn [1,0,0]: cosine 0,5 — có kết quả nhưng chưa phải bằng chứng mạnh.</summary>
    private static FakeEmbedder WeakEmbedder() => new(_ => [0.5f, 0.866f, 0f]);

    [Theory]
    [InlineData("Xin chào!", true)]
    [InlineData("hi", true)]
    [InlineData("cảm ơn bạn nhé", true)]
    [InlineData("Bạn là ai?", true)]
    [InlineData("xin chào, quy trình nghỉ phép thế nào?", false)]
    [InlineData("Lương tháng 10 của phòng IT là bao nhiêu?", false)]
    [InlineData("chào buổi sáng", false)]
    [InlineData("", false)]
    public void IsObviousSmallTalk_MatchesWholeSentenceOnly(string question, bool expected) =>
        Assert.Equal(expected, ChatPrompt.IsObviousSmallTalk(question));

    [Fact]
    public async Task Ask_ObviousSmallTalk_SkipsClassifierAndSearch()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("DOCS", "Chào bạn!");
        var embedder = new FakeEmbedder();

        var r = await new AskQueryHandler(h.Hybrid(embedder), chat, h.Audit()).Handle(new AskQuery("xin chào", P), default);

        Assert.True(r.Value!.IsChat);
        Assert.Equal(0, embedder.Calls);
        Assert.Single(chat.Prompts); // chỉ câu trả lời, không có lần phân loại
        Assert.DoesNotContain("nội dung quy chế kế toán", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_DocsQuestion_WithStrongEvidence_SkipsClassifier()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("CHAT", "Theo quy chế [1].");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("quy chế kế toán", P), default);

        Assert.False(r.Value!.IsChat);
        Assert.Single(chat.Prompts);
        Assert.DoesNotContain("Phân loại", chat.Prompts[0]);
        Assert.Contains("ĐOẠN TRÍCH", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_ShortQuestion_WithWeakEvidence_StillUsesClassifier()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("CHAT", "Chào bạn!");

        var r = await new AskQueryHandler(h.Hybrid(WeakEmbedder()), chat, h.Audit()).Handle(new AskQuery("chào buổi sáng", P), default);

        Assert.True(r.Value!.IsChat);
        Assert.Contains("Phân loại", chat.Prompts[0]);
        Assert.All(chat.Prompts, p => Assert.DoesNotContain("nội dung quy chế kế toán", p));
    }

    [Fact]
    public async Task Stream_ObviousSmallTalk_SkipsClassifierAndSearch()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("DOCS", "Chào bạn");
        var embedder = new FakeEmbedder();

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(embedder), chat, h.Audit()).Handle(new AskStreamQuery("cảm ơn", P), default));

        Assert.Equal("mode", events[0].Type);
        Assert.Equal(0, embedder.Calls);
        Assert.Single(chat.Prompts);
    }

    private sealed class NotFoundForRagChat(ScriptedChat inner) : IChatModel
    {
        public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default) =>
            messages[0].Content.Contains("ĐOẠN TRÍCH") || messages[1].Content.Contains("ĐOẠN TRÍCH")
                ? Task.FromResult(Result<string>.Success(RagPrompt.NotFoundAnswer))
                : inner.CompleteAsync(messages, ct);

        public IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default) =>
            inner.StreamAsync(messages, ct);
    }

    [Fact]
    public async Task Stream_SmallTalk_WithNoChunks_EmitsModeChatThenTokens()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("CHAT", "Xin chào bạn");

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskStreamQuery("xin chào", P), default));

        Assert.Equal(["mode", "sources", "token", "token", "token", "done"], events.Select(e => e.Type));
        Assert.Equal("chat", events[0].Text);
        Assert.Empty(events[1].Sources!);
    }

    [Fact]
    public async Task Stream_ModelStartsWithNotFound_ButIsSmallTalk_SwitchesToChatWithoutLeakingNotFound()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế", [1, 0, 0]));
        var chat = new StreamingNotFoundChat();

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(WeakEmbedder()), chat, h.Audit()).Handle(new AskStreamQuery("chào buổi sáng", P), default));

        Assert.Contains(events, e => e.Type == "mode" && e.Text == "chat");
        var text = string.Concat(events.Where(e => e.Type == "token").Select(e => e.Text));
        Assert.DoesNotContain("Không tìm thấy", text);
        Assert.Contains("Chào bạn", text);
        Assert.Empty(events.Last(e => e.Type == "sources").Sources!);
    }

    private sealed class StreamingNotFoundChat : IChatModel
    {
        public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default) =>
            Task.FromResult(Result<string>.Success("CHAT"));

        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            var rag = messages.Any(m => m.Content.Contains("ĐOẠN TRÍCH"));
            foreach (var token in (rag ? "Không tìm thấy thông tin trong tài liệu." : "Chào bạn nhé").Split(' ').Select((t, i) => i == 0 ? t : " " + t))
            {
                await Task.Yield();
                yield return token;
            }
        }
    }

    [Fact]
    public async Task Stream_RealAnswerStartingLikeNotFound_IsNotSwallowed()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế", [1, 0, 0]));
        var chat = new FakeChatModel("Không phải vậy, theo quy chế thì có [1]");

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskStreamQuery("quy chế", P), default));

        Assert.DoesNotContain(events, e => e.Type == "mode");
        // FakeChatModel tách token theo dấu cách và bỏ dấu cách, nên so sánh sau khi bỏ khoảng trắng.
        var text = string.Concat(events.Where(e => e.Type == "token").Select(e => e.Text)).Replace(" ", "");
        Assert.StartsWith("Khôngphảivậy", text);
        Assert.Contains(events, e => e.Type == "cited");
    }
}
