using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Extraction;
using CleanArch.Infrastructure.Options;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CleanArch.UnitTests.Documents;

/// <summary>Dựng các handler nạp tài liệu trên SQLite thật với repository/UoW thật, chỉ giả file store, extractor, embedder.</summary>
public sealed class IngestHarness : IDisposable
{
    public static readonly DateTime Start = new(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);

    private readonly TestDb _db = new();
    private readonly AppDbContext _ctx;

    public IngestHarness()
    {
        _ctx = _db.Context;
        Documents = new EfRepository<Document>(_ctx);
        Jobs = new EfRepository<IngestJob>(_ctx);
        Chunks = new EfRepository<DocumentChunk>(_ctx);
        Connectors = new EfRepository<Connector>(_ctx);
        Acls = new EfRepository<DocumentAcl>(_ctx);
        Runs = new EfRepository<ConnectorRun>(_ctx);
        Uow = new UnitOfWork(_ctx);
        Trash = new DocumentTrashStore(_ctx);
        Extractor = new FakeExtractor(() => Result<ExtractedContent>.Success(
            new ExtractedContent([new ExtractedPage(1, "Nội dung trang một."), new ExtractedPage(2, "Nội dung trang hai.")])));
    }

    public EfRepository<Document> Documents { get; }
    public EfRepository<IngestJob> Jobs { get; }
    public EfRepository<DocumentChunk> Chunks { get; }
    public EfRepository<Connector> Connectors { get; }
    public EfRepository<DocumentAcl> Acls { get; }
    public EfRepository<ConnectorRun> Runs { get; }
    public EfRepository<Folder> FolderRepo => new(_ctx);
    public EfRepository<FolderAcl> FolderAcls => new(_ctx);
    public UnitOfWork Uow { get; }
    public DocumentTrashStore Trash { get; }
    public InMemoryFileStore Files { get; } = new();
    public FakeIngestSignal Signal { get; } = new();
    public FixedTime Clock { get; } = new(Start);
    public FakeChunkEmbedder Embedder { get; } = new();
    public FakeOcrService Ocr { get; } = new();
    public FakeExtractor Extractor { get; set; }

    public CleanArch.Application.UseCases.Folders.FolderService Folders() => new(
        new EfRepository<Folder>(_ctx), new EfRepository<FolderAcl>(_ctx), Documents, Acls, Uow);

    public UploadDocumentCommandHandler Upload() => new(Documents, Jobs, Connectors, Acls, Folders(), Files, Uow, Signal);
    public ClaimNextIngestJobCommandHandler Claim() => new(Jobs, Documents, Uow, Clock);
    public RecoverStaleIngestJobsCommandHandler Recover() => new(Jobs, Documents, Uow, Clock);

    public ProcessIngestJobCommandHandler Process() => new(
        Jobs, Documents, Chunks, Uow, Files, [Extractor],
        new TextChunker(MsOptions.Create(new ChunkingOptions())), Embedder, Ocr, Clock,
        NullLogger<ProcessIngestJobCommandHandler>.Instance);

    public Task<Result<Application.UseCases.Documents.DTOs.UploadDocumentResultDto>> UploadText(string content, string name = "a.txt") =>
        Upload().Handle(new UploadDocumentCommand(name, new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content))), default);

    /// <summary>Upload + claim, trả id job đang ở Processing sẵn sàng cho ProcessIngestJobCommand.</summary>
    public async Task<long> UploadAndClaim(string content = "nội dung")
    {
        await UploadText(content);
        return (await Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value!.Value;
    }

    /// <summary>Context độc lập trên cùng DB, giả lập một request/tiến trình khác thay đổi dữ liệu song song.</summary>
    public AppDbContext NewContext() => _db.New();

    // Đọc lại bằng context mới để không bị tracker che mất thay đổi trong DB.
    public async Task<Document> ReloadDocument(long id) => await _db.New().Documents.AsNoTracking().SingleAsync(d => d.Id == id);
    public async Task<IngestJob> ReloadJob(long id) => await _db.New().IngestJobs.AsNoTracking().SingleAsync(j => j.Id == id);
    public async Task<List<DocumentChunk>> ReloadChunks(long documentId) =>
        await _db.New().DocumentChunks.AsNoTracking().Where(c => c.DocumentId == documentId).OrderBy(c => c.Ordinal).ToListAsync();
    public async Task<int> CountDocuments() => await _db.New().Documents.CountAsync();
    public async Task<int> CountJobs() => await _db.New().IngestJobs.CountAsync();

    public void Dispose() => _db.Dispose();
}
