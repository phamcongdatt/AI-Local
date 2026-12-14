using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Search;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.Infrastructure.Search;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Search;

public sealed class FakeEmbedder(Func<string, float[]>? embed = null, bool fail = false) : IEmbedder
{
    public int Calls { get; private set; }

    public Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(fail
            ? Result<IReadOnlyList<float[]>>.Failure("embedder lỗi")
            : Result<IReadOnlyList<float[]>>.Success(texts.Select(t => embed?.Invoke(t) ?? new float[] { 1, 0, 0 }).ToList()));
    }
}

public sealed class FakeChatModel(string answer = "Trả lời [1].", bool fail = false) : IChatModel
{
    public int Calls { get; private set; }
    public IReadOnlyList<ChatTurn>? LastMessages { get; private set; }

    public Task<Result<string>> CompleteAsync(IReadOnlyList<ChatTurn> messages, CancellationToken ct = default)
    {
        Calls++;
        LastMessages = messages;
        return Task.FromResult(fail ? Result<string>.Failure("model lỗi nội bộ") : Result<string>.Success(answer));
    }

    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<ChatTurn> messages,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        Calls++;
        LastMessages = messages;
        foreach (var token in answer.Split(' '))
        {
            await Task.Yield();
            yield return token;
        }
    }
}

/// <summary>Dựng DB SQLite + EfChunkSearch thật; dữ liệu seed gồm tài liệu, ACL và chunk kèm vector 3 chiều.</summary>
public sealed class SearchHarness : IDisposable
{
    private readonly TestDb _db = new();
    private int _nextHash;

    public SearchHarness() => ChunkSearch = new EfChunkSearch(_db.Context);

    public AppDbContext Ctx => _db.Context;
    public EfChunkSearch ChunkSearch { get; }

    public AuditRecorder Audit() => new(new EfRepository<AuditLog>(Ctx), new UnitOfWork(Ctx), TimeProvider.System);

    public HybridSearchService Hybrid(IEmbedder? embedder = null) => new(ChunkSearch, embedder ?? new FakeEmbedder());

    /// <summary>Thêm một tài liệu đã xử lý xong cùng ACL và các chunk (text, vector).</summary>
    public async Task<Document> AddDocument(string title, string[] acl, params (string Text, float[] Vector)[] chunks)
    {
        var doc = new Document
        {
            ConnectorId = Connector.ManualId,
            Title = title,
            ContentHash = (++_nextHash).ToString("D64"),
            FilePath = "x/y/z",
            MimeType = FileTypes.Text,
            Status = DocumentStatus.Done,
            Acls = acl.Select(p => new DocumentAcl { Principal = p }).ToList(),
            Chunks = chunks.Select((c, i) => new DocumentChunk
            {
                Ordinal = i, PageNumber = i + 1, Text = c.Text, Embedding = EmbeddingCodec.ToBytes(c.Vector)
            }).ToList()
        };
        Ctx.Documents.Add(doc);
        await Ctx.SaveChangesAsync();
        return doc;
    }

    public void Dispose() => _db.Dispose();
}
