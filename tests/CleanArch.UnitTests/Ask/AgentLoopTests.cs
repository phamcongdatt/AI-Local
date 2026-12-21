using CleanArch.Application.UseCases.Ask;
using CleanArch.UnitTests.Search;

namespace CleanArch.UnitTests.Ask;

/// <summary>Vòng agent nhẹ: model đánh giá đã đủ chưa, thiếu thì tìm thêm (tắt mặc định, có giới hạn vòng).</summary>
public class AgentLoopTests
{
    private static readonly string[] P = ["group:ke-toan"];

    // Câu hỏi lệch từ khoá nhưng vẫn gần nghĩa (cosine 0,5: có đoạn nhưng chưa đủ mạnh).
    private const string Question = "quyền lợi nghỉ ngơi hằng năm";
    private const string GeneralText = "quy định chung về thời giờ làm việc";
    private const string LeaveText = "chế độ phép thường niên gồm mười hai ngày";

    private static FakeEmbedder Embedder() => new(t =>
        t.Contains("quyền lợi") ? [0.5f, 0.866f, 0] : t.Contains("thường niên") ? [0, 0, 1] : [0, 0, 0.1f]);

    private static AskRetryPolicy Agent(int steps = 3) => new() { AgentEnabled = true, AgentMaxSteps = steps, MaxExtraRounds = 0 };

    private static async Task<SearchHarness> Seed()
    {
        var h = new SearchHarness();
        await h.AddDocument("Quy chế chung", P, (GeneralText, [1, 0, 0]));
        await h.AddDocument("Quy chế phép", P, (LeaveText, [0, 0, 1]));
        return h;
    }

    [Fact]
    public async Task MissingInfo_SearchesMoreAndAddsTheDocument()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("THIEU: chế độ phép thường niên", "DU", "Quy định chung [1]; phép năm mười hai ngày [2].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), Agent()).Handle(new AskQuery(Question, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(2, r.Value.Sources.Count);
        Assert.Equal(3, chat.Calls); // thiếu → tìm thêm, đủ, trả lời
    }

    [Fact]
    public async Task EnoughInfo_StopsAfterOneCheck()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("DU", "Có [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), Agent()).Handle(new AskQuery(Question, P), default);

        Assert.True(r.Value!.Found);
        Assert.Single(r.Value.Sources);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task GarbageReply_StopsSafely()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("tôi nghĩ là cần xem thêm nhiều thứ", "Có [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), Agent()).Handle(new AskQuery(Question, P), default);

        Assert.True(r.Value!.Found);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task StopsAtMaxSteps()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("THIEU: phép thường niên mười hai", "THIEU: nghỉ phép năm bao nhiêu", "THIEU: không bao giờ tới", "Có [1].");

        await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), Agent(steps: 2)).Handle(new AskQuery(Question, P), default);

        Assert.Equal(3, chat.Calls); // đúng 2 lần đánh giá + 1 lần trả lời
    }

    [Fact]
    public async Task DisabledByDefault_NoExtraModelCalls()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("Có [1].");

        await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), new AskRetryPolicy { MaxExtraRounds = 0 })
            .Handle(new AskQuery(Question, P), default);

        Assert.Equal(1, chat.Calls);
    }

    [Fact]
    public async Task UserWithoutPermission_AgentDoesNotRunAndSeesNothing()
    {
        using var h = await Seed();
        var chat = new ScriptedChatModel("THIEU: chế độ phép thường niên", "DU", "Có [1].");

        var r = await new AskQueryHandler(h.Hybrid(Embedder()), chat, h.Audit(), Agent()).Handle(new AskQuery(Question, ["group:khac"]), default);

        Assert.False(r.Value!.Found);
        Assert.Empty(r.Value.Sources);
    }

    [Theory]
    [InlineData("DU", null)]
    [InlineData("THIEU: chế độ phép thường niên", "chế độ phép thường niên")]
    [InlineData("THIẾU: \"chế độ phép thường niên\"", "chế độ phép thường niên")]
    [InlineData("THIEU: Phép năm là mười hai ngày.", null)] // model trả lời luôn thay vì nêu truy vấn
    [InlineData("THIEU: quyền lợi nghỉ ngơi hằng năm", null)] // trùng câu đã tìm
    [InlineData("THIEU", null)]
    [InlineData("THIEU:   ", null)]
    [InlineData("", null)]
    public void Parse_OnlyAcceptsAUsefulNewQuery(string output, string? expected) =>
        Assert.Equal(expected, AgentStepPrompt.Parse(output, [Question]));

    [Fact]
    public void Reformulation_RejectsAStatementThatAnswersTheQuestion() =>
        Assert.Null(QueryReformulationPrompt.Parse("Thủ đô của nước Pháp là Paris.", ["Thủ đô của nước Pháp là gì?"]));
}
