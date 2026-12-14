using CleanArch.Application.UseCases.Ask;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Chats;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Search;
using MediatR;

namespace CleanArch.UnitTests.Chats;

public class ChatSessionTests
{
    private static readonly string[] P = ["group:ke-toan"];

    /// <summary>ISender tối thiểu: chỉ chuyển AskStreamQuery sang handler thật.</summary>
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

    private static ChatAskStreamQueryHandler AskHandler(SearchHarness h, FakeChatModel chat) =>
        new(new StreamSender(new AskStreamQueryHandler(h.Hybrid(), chat, h.Audit())),
            new EfRepository<ChatSession>(h.Ctx), new EfRepository<ChatMessage>(h.Ctx), new UnitOfWork(h.Ctx), TimeProvider.System);

    private static async Task<List<AskStreamEvent>> Ask(ChatAskStreamQueryHandler handler, string user, string question, long? sessionId = null)
    {
        var list = new List<AskStreamEvent>();
        await foreach (var e in handler.Handle(new ChatAskStreamQuery(question, P, null, user, sessionId), default)) list.Add(e);
        return list;
    }

    private static GetChatSessionQueryHandler Get(SearchHarness h) =>
        new(new EfRepository<ChatSession>(h.Ctx), new EfRepository<ChatMessage>(h.Ctx));

    [Fact]
    public async Task NewSession_IsCreatedAndBothMessagesSaved_WithCitedSourcesOnly()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế A", P, ("thanh toán công tác phí trong 5 ngày", [1, 0, 0]));
        await h.AddDocument("Quy chế B", P, ("thanh toán công tác phí qua chuyển khoản", [1, 0, 0]));

        var events = await Ask(AskHandler(h, new FakeChatModel("Trong 5 ngày [2].")), "an", "thanh toán công tác phí");

        var created = Assert.Single(events, e => e.Type == "session");
        Assert.Equal("session", events[0].Type);
        Assert.Equal("thanh toán công tác phí", created.Text);

        var detail = (await Get(h).Handle(new GetChatSessionQuery("an", created.SessionId!.Value), default)).Value!;
        Assert.Equal(["user", "assistant"], detail.Messages.Select(m => m.Role));
        Assert.Contains("[2]", detail.Messages[1].Content); // FakeChatModel bỏ dấu cách khi tách token
        Assert.Equal([2], detail.Messages[1].Sources.Select(s => s.Index));
        Assert.Contains("chuyển khoản", detail.Messages[1].Sources[0].Snippet);
    }

    [Fact]
    public async Task ExistingSession_AppendsMessages_WithoutNewSessionEvent()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("thanh toán công tác phí", [1, 0, 0]));
        var handler = AskHandler(h, new FakeChatModel("Là 5 ngày [1]."));

        var first = await Ask(handler, "an", "thanh toán công tác phí");
        var id = first.Single(e => e.Type == "session").SessionId!.Value;
        var second = await Ask(handler, "an", "thanh toán công tác phí lần nữa", id);

        Assert.DoesNotContain(second, e => e.Type == "session");
        var detail = (await Get(h).Handle(new GetChatSessionQuery("an", id), default)).Value!;
        Assert.Equal(4, detail.Messages.Count);
    }

    [Fact]
    public async Task OtherUsersSession_IsRejected_AndNothingSaved()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("thanh toán công tác phí", [1, 0, 0]));
        var handler = AskHandler(h, new FakeChatModel("Là 5 ngày [1]."));
        var id = (await Ask(handler, "an", "thanh toán công tác phí")).Single(e => e.Type == "session").SessionId!.Value;

        var events = await Ask(handler, "binh", "xem trộm", id);

        Assert.Equal("error", Assert.Single(events).Type);
        Assert.Equal(2, (await Get(h).Handle(new GetChatSessionQuery("an", id), default)).Value!.Messages.Count);
        Assert.False((await Get(h).Handle(new GetChatSessionQuery("binh", id), default)).IsSuccess);
    }

    [Fact]
    public async Task List_ReturnsOnlyOwnSessions_NewestFirst_AndDeleteHidesThem()
    {
        using var h = new SearchHarness();
        await h.AddDocument("Quy chế", P, ("thanh toán công tác phí", [1, 0, 0]));
        var handler = AskHandler(h, new FakeChatModel("Ok [1]."));
        var a1 = (await Ask(handler, "an", "câu một")).Single(e => e.Type == "session").SessionId!.Value;
        await Task.Delay(5);
        var a2 = (await Ask(handler, "an", "câu hai")).Single(e => e.Type == "session").SessionId!.Value;
        await Ask(handler, "binh", "câu của bình");
        var list = new ListChatSessionsQueryHandler(new EfRepository<ChatSession>(h.Ctx));

        var mine = (await list.Handle(new ListChatSessionsQuery("an"), default)).Value!;
        Assert.Equal([a2, a1], mine.Select(s => s.Id));

        var delete = new DeleteChatSessionCommandHandler(new EfRepository<ChatSession>(h.Ctx), new UnitOfWork(h.Ctx));
        Assert.False((await delete.Handle(new DeleteChatSessionCommand("binh", a1), default)).IsSuccess);
        Assert.True((await delete.Handle(new DeleteChatSessionCommand("an", a1), default)).IsSuccess);
        Assert.Equal([a2], (await list.Handle(new ListChatSessionsQuery("an"), default)).Value!.Select(s => s.Id));
    }

    [Fact]
    public async Task Rename_OnlyByOwner()
    {
        using var h = new SearchHarness();
        var handler = AskHandler(h, new FakeChatModel("Ok."));
        var id = (await Ask(handler, "an", "câu một")).Single(e => e.Type == "session").SessionId!.Value;
        var rename = new RenameChatSessionCommandHandler(new EfRepository<ChatSession>(h.Ctx), new UnitOfWork(h.Ctx));

        Assert.False((await rename.Handle(new RenameChatSessionCommand("binh", id, "x"), default)).IsSuccess);
        Assert.True((await rename.Handle(new RenameChatSessionCommand("an", id, "  Tên mới "), default)).IsSuccess);
        Assert.Equal("Tên mới", (await Get(h).Handle(new GetChatSessionQuery("an", id), default)).Value!.Title);
    }

    [Theory]
    [InlineData("  nhiều   khoảng\ntrắng  ", "nhiều khoảng trắng")]
    public void Title_CollapsesWhitespace(string question, string expected) =>
        Assert.Equal(expected, ChatTitle.FromQuestion(question));

    [Fact]
    public void Title_TruncatesLongQuestion() =>
        Assert.EndsWith("…", ChatTitle.FromQuestion(new string('a', 200)));
}
