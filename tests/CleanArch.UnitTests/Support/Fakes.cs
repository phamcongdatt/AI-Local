using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;

namespace CleanArch.UnitTests.Support;

public sealed class FixedTime(DateTime utcNow) : TimeProvider
{
    public DateTime UtcNow { get; set; } = utcNow;
    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(UtcNow, DateTimeKind.Utc));
}

public sealed class FakeIngestSignal : IIngestSignal
{
    public int Count { get; private set; }
    public void Notify() => Count++;
}

public sealed class InMemoryFileStore : IFileStore
{
    private readonly Dictionary<string, byte[]> _files = [];

    public async Task<StoredFile> SaveAsync(Stream content, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        var path = $"{hash[..2]}/{hash.Substring(2, 2)}/{hash}";
        var existed = !_files.TryAdd(path, bytes);
        return new StoredFile(hash, path, bytes.Length, existed);
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct = default) =>
        _files.TryGetValue(path, out var b)
            ? Task.FromResult<Stream>(new MemoryStream(b))
            : throw new FileNotFoundException(path);

    public Task DeleteAsync(string path, CancellationToken ct = default)
    {
        _files.Remove(path);
        return Task.CompletedTask;
    }

    public bool Contains(string path) => _files.ContainsKey(path);

    public void Remove(string path) => _files.Remove(path);
}

public sealed class FakeExtractor(Func<Result<ExtractedContent>> extract, string mime = FileTypes.Text) : IContentExtractor
{
    public bool CanHandle(string mimeType) => mimeType == mime;
    public Task<Result<ExtractedContent>> ExtractAsync(Stream content, CancellationToken ct = default) =>
        Task.FromResult(extract());
}

public sealed class FakeChunkEmbedder : IChunkEmbedder
{
    public Func<Result<IReadOnlyList<float[]>>>? Override { get; set; }

    public Task<Result<IReadOnlyList<float[]>>> EmbedChunksAsync(
        string documentTitle, IReadOnlyList<TextChunk> chunks, CancellationToken ct = default) =>
        Task.FromResult(Override?.Invoke() ??
                        Result<IReadOnlyList<float[]>>.Success(chunks.Select(_ => new float[1024]).ToList()));
}

public sealed class FakeOcrService : IOcrService
{
    public Func<IReadOnlyCollection<int>, Result<IReadOnlyList<ExtractedPage>>>? Handler { get; set; }
    public IReadOnlyCollection<int>? LastRequestedPages { get; private set; }

    public Task<Result<IReadOnlyList<ExtractedPage>>> RecognizeAsync(
        Stream content, string mimeType, IReadOnlyCollection<int> pageNumbers, CancellationToken ct = default)
    {
        LastRequestedPages = pageNumbers;
        return Task.FromResult(Handler?.Invoke(pageNumbers) ?? Result<IReadOnlyList<ExtractedPage>>.Failure("OCR tắt."));
    }
}
