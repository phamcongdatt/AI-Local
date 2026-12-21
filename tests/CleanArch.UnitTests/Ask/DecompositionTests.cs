using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.Common;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

/// <summary>Câu hỏi nhiều ý được tách thành câu con để mỗi ý đều có đoạn tài liệu riêng.</summary>
public class DecompositionTests
{
    private static readonly string[] P = ["group:ke-toan"];

    // Nhiều ý nhưng luật không tách chắc chắn được (không có "và"/dấu "?" giữa câu) nên phải nhờ model.
    private const string TwoPartQuestion = "Quy trình nghỉ phép gồm những bước nào, còn làm thêm giờ cần xin duyệt trước bao lâu";

    // Luật tách được ngay: đúng một chữ "và" nối hai vế đủ dài.
    private const string RuleQuestion = "So sánh quy trình nghỉ phép và quy trình làm thêm giờ khác gì nhau";
    private const string Split = "Quy trình nghỉ phép như thế nào\nQuy trình làm thêm giờ như thế nào";
    private const string LeaveText = "Quy trình nghỉ phép: nộp đơn trước ba ngày";
    private const string OvertimeText = "Quy trình làm thêm giờ: xin duyệt trước một ngày";

    private static FakeEmbedder Embedder() =>
        new(t => t.Contains("nghỉ phép") ? [1, 0, 0] : t.Contains("thêm giờ") ? [0, 1, 0] : [0, 0, 1]);

    private static async Task<SearchHarness> TwoDocuments()
    {
        var h = new SearchHarness();
        await h.AddDocument("Quy trình nghỉ phép", P, (LeaveText, [1, 0, 0]));
        await h.AddDocument("Quy trình làm thêm giờ", P, (OvertimeText, [0, 1, 0]));
        return h;
    }

    [Fact]
    public async Task TwoPartQuestion_GetsChunksForBothParts()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel(Split, "Nghỉ phép [1], thêm giờ [2].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(2, chat.Calls); // một lần tách, một lần trả lời
        Assert.Contains("nộp đơn", chat.Prompts[1]);
        Assert.Contains("xin duyệt", chat.Prompts[1]);
        Assert.Contains(TwoPartQuestion, chat.Prompts[1]); // trả lời theo câu hỏi gốc
    }

    [Fact]
    public async Task RuleSplit_GetsChunksForBothPartsWithoutCallingModelToSplit()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel("Nghỉ phép [1], thêm giờ [2].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(RuleQuestion, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(1, chat.Calls); // chỉ lần trả lời, không tốn lần gọi model để tách
        Assert.Contains("nộp đơn", chat.Prompts[0]);
        Assert.Contains("xin duyệt", chat.Prompts[0]);
    }

    [Theory]
    [InlineData("So sánh quy trình nghỉ phép và quy trình làm thêm giờ khác gì nhau", 2)]
    [InlineData("Nghỉ phép gửi đơn trước mấy ngày? Hạn nộp tờ khai thuế là ngày nào?", 2)]
    [InlineData("Giờ làm việc của công ty là gì va quên mật khẩu VPN thì liên hệ ai?", 2)]
    [InlineData("Thuế và phí áp dụng cho công ty là gì", 0)] // vế "Thuế" quá ngắn, không cắt
    [InlineData("Quy trình A và B và C áp dụng cho nhân viên mới ra sao", 0)] // nhiều chữ "và": mơ hồ, để model quyết
    [InlineData("Quy trình nghỉ phép gồm những bước nào", 0)]
    public void SplitByRule_OnlySplitsWhenSure(string question, int expectedParts) =>
        Assert.Equal(expectedParts, QuestionDecomposition.SplitByRule(question, 3).Count);

    [Fact]
    public async Task SimpleQuestion_DoesNotCallModelToDecompose()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel("Nộp đơn trước ba ngày [1].");

        await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery("Quy trình nghỉ phép", P), default);

        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task ModelSaysNoSplit_FallsBackToNormalFlow()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel("KHONG_TACH", "Trả lời [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task DecomposeDisabled_NeverAsksModelToSplit()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel("Trả lời [1].");

        await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy { DecomposeEnabled = false })
            .Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task FailingModel_DoesNotThrow()
    {
        using var h = await TwoDocuments();

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), new FakeChatModel(fail: true), h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.False(r.IsSuccess); // lỗi model được báo gọn, không ném ngoại lệ
    }

    [Fact]
    public async Task SplitOverBudget_FallsBackInsteadOfHanging()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel(ScriptedChatModel.Hang, "Trả lời [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(),
            new AskRetryPolicy { Budget = TimeSpan.FromMilliseconds(150) }).Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task SubQuestions_NeverReturnChunksOutsideThePermission()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Mật", ["group:giam-doc"], ("Quy trình nghỉ phép của giám đốc là mật", [1, 0, 0]));
        var chat = new ScriptedChatModel(Split, RagPrompt.NotFoundAnswer);

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
            .Handle(new AskQuery(TwoPartQuestion, P), default);

        Assert.False(r.Value!.Found);
        Assert.All(chat.Prompts, p => Assert.DoesNotContain("là mật", p));
    }

    [Fact]
    public async Task Stream_AnnouncesTheSubQuestions()
    {
        using var h = await TwoDocuments();
        var chat = new ScriptedChatModel(Split, "Nghỉ phép [1], thêm giờ [2]");

        var events = new List<AskStreamEvent>();
        await foreach (var e in new AskStreamQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy())
                           .Handle(new AskStreamQuery(TwoPartQuestion, P), default))
            events.Add(e);

        Assert.Contains(events, e => e.Type == "rewrite" && e.Text!.StartsWith("Tách thành:"));
        Assert.Contains(events, e => e.Type == "sources" && e.Sources!.Count == 2);
    }

    [Theory]
    [InlineData("Quy trình nghỉ phép", false)]
    [InlineData("Quy trình nghỉ phép của nhân viên chính thức là gì vậy", false)]
    [InlineData("So sánh quy trình nghỉ phép và quy trình làm thêm giờ", true)]
    [InlineData("Nghỉ phép bao nhiêu ngày? Làm thêm giờ được trả bao nhiêu?", true)]
    public void LooksMultiPart_OnlyForLongQuestionsWithMarkers(string question, bool expected) =>
        Assert.Equal(expected, QuestionDecomposition.LooksMultiPart(question));

    [Fact]
    public void Parse_CleansListMarkers_DropsDuplicatesAndCapsCount()
    {
        var subs = QuestionDecomposition.Parse("1. Câu một\n- Câu hai\nCâu hai\n\"Câu ba\"\nCâu bốn", "gốc", 3);

        Assert.Equal(["Câu một", "Câu hai", "Câu ba"], subs);
    }

    [Theory]
    [InlineData("KHONG_TACH")]
    [InlineData("Chỉ một câu")]
    [InlineData("")]
    public void Parse_LessThanTwoSubQuestions_ReturnsEmpty(string output) =>
        Assert.Empty(QuestionDecomposition.Parse(output, "gốc", 3));
}
