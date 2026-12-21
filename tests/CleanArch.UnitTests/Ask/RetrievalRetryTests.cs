using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

/// <summary>Tự sửa khi tìm lần đầu yếu: viết lại truy vấn rồi tìm lại (có giới hạn vòng và thời gian).</summary>
public class RetrievalRetryTests
{
    private static readonly string[] P = ["group:ke-toan"];

    // Câu hỏi diễn đạt lệch hẳn so với tài liệu: không trùng từ khoá, và vector ngữ nghĩa nằm ngoài ngưỡng.
    private const string OffWording = "quyền lợi nghỉ ngơi hằng năm";
    private const string Reformulated = "chế độ phép thường niên";
    private const string DocText = "chế độ phép thường niên gồm mười hai ngày";

    private static FakeEmbedder Embedder() => new(t => t.Contains("thường niên") ? [1, 0, 0] : [0, 0, 1]);

    [Fact]
    public async Task WeakFirstSearch_ReformulatesAndFindsTheDocument()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(Reformulated, "Có mười hai ngày [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(OffWording, P), default);

        Assert.True(r.Value!.Found);
        Assert.Single(r.Value.Sources);
        Assert.Equal(2, chat.Calls); // một lần viết lại, một lần trả lời
        Assert.Contains(OffWording, chat.Prompts[1]); // trả lời theo câu hỏi gốc của người dùng
    }

    [Fact]
    public async Task WithoutRetryPolicy_BehavesAsBefore()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit()).Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task DisabledPolicy_DoesNotRetry()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy { Enabled = false })
            .Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task StrongFirstSearch_DoesNotCallModelForReformulation()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel("Mười hai ngày [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(Reformulated, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task QuestionWithTooFewKeywords_DoesNotRetry()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(RagPrompt.NotFoundAnswer);

        await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy()).Handle(new AskQuery("nghỉ", P), default);

        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task UselessReformulation_StopsAndFallsBackToNotFound()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        // Model trả lại đúng câu gốc (không có gì mới để thử), rồi trả lời "không tìm thấy".
        var chat = new ScriptedChatModel(OffWording, RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task FailingModel_DoesNotThrow()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), new FakeChatModel(fail: true), h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
    }

    [Fact]
    public async Task RetriedSearch_NeverReturnsChunksOutsideThePermission()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Mật", ["group:giam-doc"], ("chế độ phép thường niên của ban giám đốc là mật", [1, 0, 0]));
        var chat = new ScriptedChatModel(Reformulated, RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
        Assert.Empty(r.Value.Sources);
        Assert.All(chat.Prompts, p => Assert.DoesNotContain("là mật", p));
    }

    [Fact]
    public async Task ReformulationOverBudget_KeepsFirstResultInsteadOfHanging()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(ScriptedChatModel.Hang, RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(),
            new AskRetryPolicy { Budget = TimeSpan.FromMilliseconds(150) }).Handle(new AskQuery(OffWording, P), default);

        Assert.False(r.Value!.Found);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task Stream_AnnouncesTheReformulatedQuery()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế phép", P, (DocText, [1, 0, 0]));
        var chat = new ScriptedChatModel(Reformulated, "Có mười hai ngày [1]");

        var events = new List<AskStreamEvent>();
        await foreach (var e in new AskStreamQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
                           .Handle(new AskStreamQuery(OffWording, P), default))
            events.Add(e);

        Assert.Contains(events, e => e.Type == "rewrite" && e.Text == Reformulated);
        Assert.Contains(events, e => e.Type == "sources" && e.Sources!.Count == 1);
        Assert.Contains(events, e => e.Type == "done");
    }
}

/// <summary>Model giả trả lần lượt các câu đã định; <see cref="Hang"/> treo tới khi bị huỷ.</summary>
internal sealed class ScriptedChatModel(params string[] script) : IChatModel
{
    public const string Hang = "\0hang";
    private readonly Queue<string> _script = new(script);

    public int Calls { get; private set; }
    public List<string> Prompts { get; } = [];

    public async Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
    {
        Calls++;
        Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
        var next = _script.Count > 0 ? _script.Dequeue() : RagPrompt.NotFoundAnswer;
        if (next == Hang) await Task.Delay(Timeout.Infinite, ct);
        return Result<string>.Success(next);
    }

    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        Calls++;
        Prompts.Add(string.Join("\n", messages.Select(m => m.Content)));
        var next = _script.Count > 0 ? _script.Dequeue() : RagPrompt.NotFoundAnswer;
        foreach (var token in next.Split(' '))
        {
            await Task.Yield();
            yield return token;
        }
    }
}
