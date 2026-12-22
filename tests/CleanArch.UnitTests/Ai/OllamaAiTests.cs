using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Ai;

public class OllamaAiTests
{
    private sealed class FakeGenerator(Func<IEnumerable<string>, GeneratedEmbeddings<Embedding<float>>> fn)
        : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null, CancellationToken ct = default) => Task.FromResult(fn(values));
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class FakeChatClient(Func<IEnumerable<ChatMessage>, ChatResponse> fn) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken ct = default) => Task.FromResult(fn(messages));

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var part in new[] { "Xin ", "chào" })
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, part);
                await Task.Yield();
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task Embedder_ReturnsVectorsInOrder()
    {
        var gen = new FakeGenerator(v => new GeneratedEmbeddings<Embedding<float>>(
            v.Select((_, i) => new Embedding<float>(new float[] { i, i + 1 })).ToList()));
        var r = await new OllamaEmbedder(gen, NullLogger<OllamaEmbedder>.Instance).EmbedAsync(["a", "b"]);

        Assert.True(r.IsSuccess);
        Assert.Equal(2, r.Value!.Count);
        Assert.Equal(new float[] { 1, 2 }, r.Value[1]);
    }

    [Fact]
    public async Task Embedder_EmptyInput_ReturnsEmptySuccessWithoutCalling()
    {
        var gen = new FakeGenerator(_ => throw new InvalidOperationException("không được gọi"));
        var r = await new OllamaEmbedder(gen, NullLogger<OllamaEmbedder>.Instance).EmbedAsync([]);
        Assert.True(r.IsSuccess);
        Assert.Empty(r.Value!);
    }

    [Fact]
    public async Task Embedder_ModelUnreachable_ReturnsFailure()
    {
        var gen = new FakeGenerator(_ => throw new HttpRequestException("down"));
        var r = await new OllamaEmbedder(gen, NullLogger<OllamaEmbedder>.Instance).EmbedAsync(["a"]);
        Assert.False(r.IsSuccess);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public async Task Chat_MapsRolesAndReturnsText()
    {
        IEnumerable<ChatMessage>? seen = null;
        var client = new FakeChatClient(m => { seen = m; return new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")); });
        var r = await new OllamaChatModel(client, NullLogger<OllamaChatModel>.Instance).CompleteAsync(
            [new ChatTurn(ChatTurnRole.System, "s"), new ChatTurn(ChatTurnRole.User, "u")]);

        Assert.True(r.IsSuccess);
        Assert.Equal("ok", r.Value);
        Assert.Equal([ChatRole.System, ChatRole.User], seen!.Select(m => m.Role).ToArray());
    }

    [Fact]
    public async Task Chat_Stream_YieldsTokens()
    {
        var model = new OllamaChatModel(new FakeChatClient(_ => new ChatResponse()), NullLogger<OllamaChatModel>.Instance);
        var parts = new List<string>();
        await foreach (var t in model.StreamAsync([new ChatTurn(ChatTurnRole.User, "hi")])) parts.Add(t);
        Assert.Equal("Xin chào", string.Concat(parts));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"model\":\"m\",\"message\":{\"role\":\"assistant\",\"content\":\"ok\"},\"done\":true}\n")
            };
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Chat_SendsThinkingDisabledToOllama(bool stream)
    {
        var handler = new CaptureHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://ollama/") };
        var model = new OllamaChatModel(new OllamaSharp.OllamaApiClient(http, "m"), NullLogger<OllamaChatModel>.Instance);
        ChatTurn[] turns = [new ChatTurn(ChatTurnRole.User, "hi")];

        if (stream) await foreach (var _ in model.StreamAsync(turns)) { }
        else await model.CompleteAsync(turns);

        Assert.Contains("\"think\":false", handler.Body);
    }
}
