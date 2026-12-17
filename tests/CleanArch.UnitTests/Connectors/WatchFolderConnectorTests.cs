using System.Text;
using System.Text.Json;
using CleanArch.Application.Common.Behaviors;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Connectors.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Connectors;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Documents;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Connectors;

public sealed class WatchFolderConnectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kv-watch-" + Guid.NewGuid().ToString("N"));
    private readonly IngestHarness _h = new();

    public WatchFolderConnectorTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        _h.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string Config(int stableSeconds = 0) => JsonSerializer.Serialize(new
    {
        path = _root,
        stableSeconds,
        folderAcl = new Dictionary<string, string[]> { ["KeToan"] = ["GROUP:Ke-Toan"] },
        defaultAcl = new[] { "role:admin" }
    });

    private void Write(string relative, string content)
    {
        var full = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, Encoding.UTF8);
    }

    private async Task<long> AddConnector(string? configJson, bool enabled = true)
    {
        var c = new Connector { Name = "watch", Type = ConnectorType.WatchFolder, ConfigJson = configJson, IsEnabled = enabled };
        await _h.Connectors.AddAsync(c);
        await _h.Uow.SaveChangesAsync();
        return c.Id;
    }

    private ISender Mediator()
    {
        var auditCtx = _h.NewContext();
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton(TimeProvider.System);
        s.AddSingleton<IRepository<Document>>(_h.Documents);
        s.AddSingleton<IRepository<IngestJob>>(_h.Jobs);
        s.AddSingleton<IRepository<Connector>>(_h.Connectors);
        s.AddSingleton<IRepository<DocumentAcl>>(_h.Acls);
        s.AddSingleton<IRepository<ConnectorRun>>(_h.Runs);
        s.AddSingleton(_h.Folders());
        s.AddSingleton<IFileStore>(_h.Files);
        s.AddSingleton<IUnitOfWork>(_h.Uow);
        s.AddSingleton<IIngestSignal>(_h.Signal);
        s.AddSingleton(new AuditRecorder(new EfRepository<AuditLog>(auditCtx), new UnitOfWork(auditCtx), TimeProvider.System));
        s.AddSingleton<IConnector>(new WatchFolderConnector(TimeProvider.System, NullLogger<WatchFolderConnector>.Instance));
        var assembly = typeof(RunConnectorSyncCommand).Assembly;
        s.AddMediatR(c => c.RegisterServicesFromAssembly(assembly));
        s.AddValidatorsFromAssembly(assembly);
        s.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        return s.BuildServiceProvider().GetRequiredService<ISender>();
    }

    private static async Task<ConnectorSyncResultDto> RunOne(ISender sender, long connectorId)
    {
        var r = await sender.Send(new RunConnectorSyncCommand(connectorId));
        return Assert.Single(r.Value!);
    }

    [Fact]
    public async Task Sync_RecordsOneRunPerConnector_WithCounts()
    {
        Write("a.txt", "một");
        Write("b.txt", "hai");
        var id = await AddConnector(Config());

        await RunOne(Mediator(), id);

        var run = Assert.Single(await _h.Runs.ListAsync(r => r.ConnectorId == id, r => new { r.Scanned, r.Ingested, r.Failed, r.Error },
            r => r.Id, 0, 10));
        Assert.Equal(2, run.Scanned);
        Assert.Equal(2, run.Ingested);
        Assert.Equal(0, run.Failed);
        Assert.Null(run.Error);
    }

    [Fact]
    public async Task NewFile_IsIngested_WithConnectorAclFromFolderRule()
    {
        Write("KeToan/bao-cao.txt", "doanh thu quý bốn");
        var id = await AddConnector(Config());

        var result = await RunOne(Mediator(), id);

        Assert.Equal(new ConnectorSyncResultDto(id, 1, 1, 0, 0), result);
        var doc = await _h.Documents.FirstOrDefaultAsync(d => d.ConnectorId == id, d => new { d.Id, d.ExternalId });
        Assert.Equal("KeToan/bao-cao.txt", doc!.ExternalId);
        var acl = await _h.Acls.ListAsync(a => a.DocumentId == doc.Id, a => new { a.Principal, a.Source }, a => a.Principal, 0, 10);
        Assert.Equal(["group:ke-toan", "role:admin"], acl.Select(a => a.Principal));
        Assert.All(acl, a => Assert.Equal(AclSource.Connector, a.Source));
    }

    [Fact]
    public async Task SecondRun_WithoutChanges_SkipsFile()
    {
        Write("a.txt", "nội dung");
        var id = await AddConnector(Config());
        var sender = Mediator();
        await RunOne(sender, id);

        var second = await RunOne(sender, id);

        Assert.Equal(new ConnectorSyncResultDto(id, 1, 0, 1, 0), second);
        Assert.Equal(1, await _h.CountDocuments());
    }

    [Fact]
    public async Task ChangedContent_CreatesNewVersion_AndKeepsOldOneNotCurrent()
    {
        Write("a.txt", "bản một");
        var id = await AddConnector(Config());
        var sender = Mediator();
        await RunOne(sender, id);

        Write("a.txt", "bản hai dài hơn bản một");
        var second = await RunOne(sender, id);

        Assert.Equal(1, second.Ingested);
        var versions = await _h.Documents.ListAsync(d => d.ConnectorId == id, d => new { d.Version, d.IsCurrent }, d => d.Version, 0, 10);
        Assert.Equal([(1, false), (2, true)], versions.Select(v => (v.Version, v.IsCurrent)));
    }

    [Fact]
    public async Task ChangedContent_WithRevokedFolderAcl_DropsConnectorPrincipalButKeepsManual()
    {
        Write("KeToan/a.txt", "x");
        var id = await AddConnector(Config());
        var sender = Mediator();
        await RunOne(sender, id);
        var docId = (await _h.Documents.FirstOrDefaultAsync(d => d.ConnectorId == id, d => d.Id));

        var connector = await _h.Connectors.GetByIdAsync(id);
        connector!.ConfigJson = JsonSerializer.Serialize(new { path = _root, stableSeconds = 0 });
        _h.Connectors.Update(connector);
        await _h.Uow.SaveChangesAsync();
        Write("KeToan/a.txt", "nội dung đã đổi nên chạy lại ACL");
        await RunOne(sender, id);

        var newDocId = await _h.Documents.FirstOrDefaultAsync(d => d.ConnectorId == id && d.IsCurrent, d => d.Id);
        Assert.NotEqual(docId, newDocId);
        Assert.Empty(await _h.Acls.ListAsync(a => a.DocumentId == newDocId, a => a.Principal, a => a.Principal, 0, 10));
    }

    [Fact]
    public async Task FileChangedTooRecently_IsNotScannedYet()
    {
        Write("a.txt", "đang ghi dở");
        var id = await AddConnector(Config(stableSeconds: 3600));

        var result = await RunOne(Mediator(), id);

        Assert.Equal(0, result.Scanned);
        Assert.Equal(0, await _h.CountDocuments());
    }

    [Fact]
    public async Task FileHeldOpenForWriting_IsNotScannedYet()
    {
        Write("a.txt", "x");
        var id = await AddConnector(Config());

        await using (new FileStream(Path.Combine(_root, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            var result = await RunOne(Mediator(), id);
            Assert.Equal(0, result.Scanned);
        }
    }

    [Fact]
    public async Task UnsupportedHiddenAndOfficeTempFiles_AreIgnored()
    {
        Write("tool.exe", "x");
        Write(".hidden.txt", "x");
        Write("~$tam.docx", "x");
        Write("ok.txt", "x");
        var id = await AddConnector(Config());

        var result = await RunOne(Mediator(), id);

        Assert.Equal(1, result.Scanned);
    }

    [Fact]
    public async Task MissingFolder_ReportsErrorWithoutThrowing()
    {
        var id = await AddConnector(JsonSerializer.Serialize(new { path = Path.Combine(_root, "khong-co") }));

        var result = await RunOne(Mediator(), id);

        Assert.NotNull(result.Error);
        Assert.Equal(0, result.Scanned);
    }

    [Fact]
    public async Task DisabledConnector_IsNotRun()
    {
        Write("a.txt", "x");
        await AddConnector(Config(), enabled: false);

        var r = await Mediator().Send(new RunConnectorSyncCommand());

        Assert.Empty(r.Value!);
        Assert.Equal(0, await _h.CountDocuments());
    }

    [Fact]
    public async Task ConnectorWithoutRules_GivesNoAcl_DenyByDefault()
    {
        Write("a.txt", "x");
        var id = await AddConnector(JsonSerializer.Serialize(new { path = _root, stableSeconds = 0 }));

        await RunOne(Mediator(), id);

        var docId = await _h.Documents.FirstOrDefaultAsync(d => d.ConnectorId == id, d => d.Id);
        Assert.Empty(await _h.Acls.ListAsync(a => a.DocumentId == docId, a => a.Principal, a => a.Principal, 0, 10));
    }

    [Fact]
    public async Task Fetch_RejectsExternalIdOutsideRoot()
    {
        var connector = new WatchFolderConnector(TimeProvider.System, NullLogger<WatchFolderConnector>.Instance);
        var context = new ConnectorContext(1, Config());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            connector.FetchAsync(context, new ConnectorChange("../ngoai.txt", "ngoai.txt", 1, DateTime.UtcNow)));
    }

    [Fact]
    public async Task Test_ReportsInvalidAndValidConfig()
    {
        var connector = new WatchFolderConnector(TimeProvider.System, NullLogger<WatchFolderConnector>.Instance);

        Assert.False((await connector.TestAsync(new ConnectorContext(1, null))).IsSuccess);
        Assert.False((await connector.TestAsync(new ConnectorContext(1, "{không phải json"))).IsSuccess);
        Assert.True((await connector.TestAsync(new ConnectorContext(1, Config()))).IsSuccess);
    }
}
