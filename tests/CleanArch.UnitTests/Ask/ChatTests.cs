using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

/// <summary>
/// Phân biệt xã giao với câu hỏi tài liệu không cần model phân loại: có đoạn tìm được thì đi RAG, không có thì một lần gọi
/// model (không kèm đoạn trích) tự đáp xã giao hoặc trả đúng câu "không tìm thấy".
/// </summary>
public class ChatTests
{
    private static readonly string[] P = ["group:ke-toan"];

    /// <summary>Model giả: luôn trả <paramref name="reply"/>; ghi lại mọi prompt đã nhận.</summary>
    private sealed class ScriptedChat(string reply) : IChatModel
    {
        public List<string> Prompts { get; } = [];

        public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
        {
            Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
            return Task.FromResult(Result<string>.Success(reply));
        }

        public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
            foreach (var token in reply.Split(' ').Select((t, i) => i == 0 ? t : " " + t))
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
    public async Task Ask_ObviousSmallTalk_RepliesWithFixedAnswer_WithoutSearchOrModel()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("không được dùng tới");
        var embedder = new FakeEmbedder();

        var r = await new AskQueryHandler(h.Hybrid(embedder), chat, h.Audit()).Handle(new AskQuery("xin chào", P), default);

        Assert.True(r.Value!.IsChat);
        Assert.Equal(ChatPrompt.FixedReply("xin chào"), r.Value.Answer);
        Assert.Empty(r.Value.Sources);
        Assert.Equal(0, embedder.Calls);
        Assert.Empty(chat.Prompts); // không gọi model: nhanh và không lẫn ngôn ngữ
    }

    [Fact]
    public async Task Ask_NoChunks_SmallTalk_RepliesInOneCall_WithoutSourcesOrChunks()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("Chào bạn, chúc một ngày tốt lành!");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("chào buổi sáng", P), default);

        Assert.True(r.IsSuccess);
        Assert.True(r.Value!.IsChat);
        Assert.Equal("Chào bạn, chúc một ngày tốt lành!", r.Value.Answer);
        Assert.Empty(r.Value.Sources);
        Assert.Single(chat.Prompts);
        Assert.DoesNotContain("ĐOẠN TRÍCH", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_NoChunks_ModelSaysNotFound_ReturnsNotFoundNotChat()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat(RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("lương giám đốc", P), default);

        Assert.False(r.Value!.IsChat);
        Assert.False(r.Value.Found);
        Assert.Equal(RagPrompt.NotFoundAnswer, r.Value.Answer);
        Assert.Single(chat.Prompts); // không còn lần gọi phân loại riêng
    }

    [Fact]
    public async Task Ask_NoPermittedChunks_NeverSendsChunksToModel()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Mật", ["group:giam-doc"], ("lương giám đốc là 100 triệu", [1, 0, 0]));
        var chat = new ScriptedChat(RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("lương giám đốc", P), default);

        Assert.Equal(RagPrompt.NotFoundAnswer, r.Value!.Answer);
        Assert.All(chat.Prompts, p => Assert.DoesNotContain("100 triệu", p));
    }

    [Fact]
    public async Task Ask_NoChunks_ReplyPromptLimitsLength()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("Chào bạn");

        await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("chào buổi sáng", P), default);

        Assert.Contains("tối đa 2 câu", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_DocsQuestion_WithStrongEvidence_SingleRagCall()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("Theo quy chế [1].");

        var r = await new AskQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskQuery("quy chế kế toán", P), default);

        Assert.False(r.Value!.IsChat);
        Assert.Single(chat.Prompts);
        Assert.Contains("ĐOẠN TRÍCH", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_WeakEvidence_StillGoesThroughRag_InOneCall()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("Theo quy chế [1].");

        var r = await new AskQueryHandler(h.Hybrid(WeakEmbedder()), chat, h.Audit()).Handle(new AskQuery("thông tin về quy chế", P), default);

        Assert.False(r.Value!.IsChat);
        Assert.Single(chat.Prompts);
        Assert.Contains("ĐOẠN TRÍCH", chat.Prompts[0]);
    }

    [Fact]
    public async Task Ask_WeakEvidence_AnswerWithoutCitation_IsTreatedAsChat_WithoutSources()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("Chúc bạn một ngày tốt lành!");

        var r = await new AskQueryHandler(h.Hybrid(WeakEmbedder()), chat, h.Audit()).Handle(new AskQuery("chúc bạn buổi sáng vui vẻ", P), default);

        Assert.True(r.Value!.IsChat);
        Assert.False(r.Value.Found);
        Assert.Empty(r.Value.Sources);
    }

    [Fact]
    public async Task Stream_ObviousSmallTalk_SkipsSearch()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("nội dung quy chế kế toán", [1, 0, 0]));
        var chat = new ScriptedChat("không được dùng tới");
        var embedder = new FakeEmbedder();

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(embedder), chat, h.Audit()).Handle(new AskStreamQuery("cảm ơn", P), default));

        Assert.Equal(["mode", "sources", "token", "done"], events.Select(e => e.Type));
        Assert.Equal(0, embedder.Calls);
        Assert.Empty(chat.Prompts); // câu đáp có sẵn, không gọi model
    }

    [Fact]
    public async Task Stream_NoChunks_SmallTalk_EmitsModeChatThenTokens()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat("Chào bạn nhé");

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskStreamQuery("chào buổi sáng", P), default));

        Assert.Equal(["mode", "sources", "token", "token", "token", "done"], events.Select(e => e.Type));
        Assert.Equal("chat", events[0].Text);
        Assert.Empty(events[1].Sources!);
        Assert.Single(chat.Prompts);
    }

    [Fact]
    public async Task Stream_NoChunks_ModelSaysNotFound_EmitsNotFoundWithoutChatMode()
    {
        using var h = new SearchHarness();
        var chat = new ScriptedChat(RagPrompt.NotFoundAnswer);

        var events = await Collect(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit()).Handle(new AskStreamQuery("lương giám đốc", P), default));

        Assert.DoesNotContain(events, e => e.Type == "mode");
        Assert.Equal(RagPrompt.NotFoundAnswer, string.Concat(events.Where(e => e.Type == "token").Select(e => e.Text)));
        Assert.Empty(events.Last(e => e.Type == "sources").Sources!);
        Assert.Equal("done", events.Last().Type);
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
