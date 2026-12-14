using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Extraction;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CleanArch.UnitTests.Extraction;

public class ChunkEmbedderTests
{
    private sealed class FakeEmbedder(Func<IReadOnlyList<string>, int, Result<IReadOnlyList<float[]>>> fn) : IEmbedder
    {
        public int Calls { get; private set; }
        public Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
            Task.FromResult(fn(texts, ++Calls));
    }

    private static ChunkEmbedder Create(IEmbedder embedder, int batch = 3, int parallel = 1, int attempts = 3) =>
        new(embedder, MsOptions.Create(new AiOptions
        {
            EmbeddingBatchSize = batch, EmbeddingMaxParallel = parallel,
            EmbeddingMaxAttempts = attempts, EmbeddingRetryDelayMs = 0, EmbeddingDimensions = 1024
        }), NullLogger<ChunkEmbedder>.Instance);

    private static List<TextChunk> Chunks(int n) =>
        Enumerable.Range(0, n).Select(i => new TextChunk(i, 1, $"c{i}", null)).ToList();

    // Vector có phần tử đầu = số thứ tự đoạn (đọc từ "c{i}") để kiểm tra giữ đúng thứ tự.
    private static float[] VectorFor(string input)
    {
        var v = new float[1024];
        v[0] = float.Parse(input[(input.LastIndexOf('c') + 1)..]);
        return v;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Embeds_InBatches_KeepingOrder(int parallel)
    {
        var fake = new FakeEmbedder((texts, _) =>
            Result<IReadOnlyList<float[]>>.Success(texts.Select(VectorFor).ToList()));

        var r = await Create(fake, batch: 3, parallel: parallel).EmbedChunksAsync("Tiêu đề", Chunks(8));

        Assert.True(r.IsSuccess);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => (float)i), r.Value!.Select(v => v[0]));
        Assert.Equal(3, fake.Calls); // 8 đoạn / lô 3
    }

    [Fact]
    public async Task IncludesTitleBeforeChunkText()
    {
        IReadOnlyList<string>? seen = null;
        var fake = new FakeEmbedder((texts, _) =>
        {
            seen = texts;
            return Result<IReadOnlyList<float[]>>.Success(texts.Select(VectorFor).ToList());
        });

        await Create(fake).EmbedChunksAsync("HopDong_ABC", Chunks(1));

        Assert.Equal("HopDong_ABC\nc0", seen![0]);
    }

    [Fact]
    public async Task RetriesFailedBatch_ThenSucceeds()
    {
        var fake = new FakeEmbedder((texts, call) => call < 3
            ? Result<IReadOnlyList<float[]>>.Failure("Ollama bận")
            : Result<IReadOnlyList<float[]>>.Success(texts.Select(VectorFor).ToList()));

        var r = await Create(fake).EmbedChunksAsync("t", Chunks(2));

        Assert.True(r.IsSuccess);
        Assert.Equal(3, fake.Calls);
    }

    [Fact]
    public async Task GivesUp_AfterMaxAttempts_WithError()
    {
        var fake = new FakeEmbedder((_, _) => Result<IReadOnlyList<float[]>>.Failure("Ollama chết"));

        var r = await Create(fake, attempts: 3).EmbedChunksAsync("t", Chunks(2));

        Assert.False(r.IsSuccess);
        Assert.Equal("Ollama chết", r.Error);
        Assert.Equal(3, fake.Calls);
    }

    [Fact]
    public async Task WrongDimension_IsRejected()
    {
        var fake = new FakeEmbedder((texts, _) =>
            Result<IReadOnlyList<float[]>>.Success(texts.Select(_ => new float[768]).ToList()));

        var r = await Create(fake, attempts: 1).EmbedChunksAsync("t", Chunks(1));

        Assert.False(r.IsSuccess);
        Assert.Contains("1024", r.Error);
    }
}
