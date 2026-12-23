using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using Xunit;

namespace CleanArch.UnitTests.Ask;

public class ContextCompressorTests
{
    private sealed class TopicEmbedder : IEmbedder
    {
        public Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
            Task.FromResult(Result<IReadOnlyList<float[]>>.Success(
                texts.Select(t => t.Contains("muộn") ? new float[] { 1, 0 } : [0, 1]).ToList()));
    }

    private static readonly ChunkHit Hit = new(1, 1, "Quy chế", null, 0,
        "Điều 3. Giờ làm việc.\nCâu A.\nCâu B.\nCâu C.\nĐi muộn quá 3 lần bị nhắc nhở.\nCâu D.\nCâu E.\nCâu F.", 1);

    private static ContextCompressor Compressor(bool enabled) =>
        new(new TopicEmbedder(), new AskCompressionPolicy { Enabled = enabled, MinChunkLength = 0, KeepRatio = 0.5 });

    [Fact]
    public async Task KeepsHeadingAndRelevantSentenceWithNeighbours()
    {
        var text = (await Compressor(true).CompressAsync("đi muộn thì sao", [Hit], default))[0].Text;

        Assert.StartsWith("Điều 3.", text);
        Assert.Contains("Câu C.\nĐi muộn quá 3 lần bị nhắc nhở.\nCâu D.", text);
        Assert.DoesNotContain("Câu F.", text);
    }

    [Fact]
    public async Task Disabled_ReturnsOriginal() =>
        Assert.Equal(Hit.Text, (await Compressor(false).CompressAsync("đi muộn", [Hit], default))[0].Text);
}
