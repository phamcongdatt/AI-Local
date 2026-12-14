using System.Text.Json;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Connectors;
using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Connectors;
using CleanArch.UnitTests.Documents;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArch.UnitTests.Connectors;

public sealed class ConnectorManagementTests : IDisposable
{
    private readonly IngestHarness _h = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "kv-mgmt-" + Guid.NewGuid().ToString("N"));

    public ConnectorManagementTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        _h.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private IConnector[] Implementations =>
        [new WatchFolderConnector(TimeProvider.System, NullLogger<WatchFolderConnector>.Instance)];

    private static string FolderConfig(string path) => JsonSerializer.Serialize(new { path });

    private async Task<long> AddAsync(ConnectorType type, string? config)
    {
        var c = new Connector { Name = "n", Type = type, ConfigJson = config };
        await _h.Connectors.AddAsync(c);
        await _h.Uow.SaveChangesAsync();
        return c.Id;
    }

    [Fact]
    public async Task Update_Rest_ChangesNameAndWebhook_ButKeepsApiKey()
    {
        var created = (await new CreateConnectorCommandHandler(_h.Connectors, _h.Uow, Implementations)
            .Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest, WebhookUrl: "https://a.local/h"), default)).Value!;
        var handler = new UpdateConnectorCommandHandler(_h.Connectors, _h.Uow, Implementations);

        var r = await handler.Handle(new UpdateConnectorCommand(created.Id, " ERP 2 ", WebhookUrl: "https://b.local/h"), default);

        Assert.True(r.IsSuccess);
        var stored = await _h.Connectors.FirstOrDefaultAsync(c => c.Id == created.Id, c => new { c.Name, c.ConfigJson });
        Assert.Equal("ERP 2", stored!.Name);
        Assert.Equal("https://b.local/h", RestConnectorConfig.TryParse(stored.ConfigJson)!.WebhookUrl);
        var auth = await new AuthenticateConnectorApiKeyQueryHandler(_h.Connectors)
            .Handle(new AuthenticateConnectorApiKeyQuery(created.Id, created.ApiKey), default);
        Assert.True(auth.IsSuccess);
    }

    [Fact]
    public async Task Update_WatchFolder_RejectsBadConfig_AndKeepsOld()
    {
        var id = await AddAsync(ConnectorType.WatchFolder, FolderConfig(_folder));
        var handler = new UpdateConnectorCommandHandler(_h.Connectors, _h.Uow, Implementations);

        var bad = await handler.Handle(new UpdateConnectorCommand(id, "x", FolderConfig(Path.Combine(_folder, "khong-co"))), default);

        Assert.False(bad.IsSuccess);
        Assert.Equal(FolderConfig(_folder), await _h.Connectors.FirstOrDefaultAsync(c => c.Id == id, c => c.ConfigJson));
    }

    [Fact]
    public async Task UpdateAndDelete_RejectManual_AndNotFound()
    {
        var update = new UpdateConnectorCommandHandler(_h.Connectors, _h.Uow, Implementations);
        var delete = new DeleteConnectorCommandHandler(_h.Connectors, _h.Uow);

        Assert.False((await update.Handle(new UpdateConnectorCommand(Connector.ManualId, "x"), default)).IsSuccess);
        Assert.False((await delete.Handle(new DeleteConnectorCommand(Connector.ManualId), default)).IsSuccess);
        Assert.Equal(SetConnectorEnabledCommandHandler.NotFound, (await delete.Handle(new DeleteConnectorCommand(9999), default)).Error);
    }

    [Fact]
    public async Task Delete_HidesConnector_AndRejectsItsApiKey()
    {
        var created = (await new CreateConnectorCommandHandler(_h.Connectors, _h.Uow, Implementations)
            .Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest), default)).Value!;

        var r = await new DeleteConnectorCommandHandler(_h.Connectors, _h.Uow).Handle(new DeleteConnectorCommand(created.Id), default);

        Assert.True(r.IsSuccess);
        var list = (await new ListConnectorsQueryHandler(_h.Connectors).Handle(new ListConnectorsQuery(), default)).Value!;
        Assert.DoesNotContain(list, c => c.Id == created.Id);
        var auth = await new AuthenticateConnectorApiKeyQueryHandler(_h.Connectors)
            .Handle(new AuthenticateConnectorApiKeyQuery(created.Id, created.ApiKey), default);
        Assert.False(auth.IsSuccess);
    }

    [Fact]
    public async Task ListRuns_ReturnsNewestFirst_AndNotFoundForUnknownConnector()
    {
        var id = await AddAsync(ConnectorType.WatchFolder, FolderConfig(_folder));
        foreach (var (hour, ingested) in new[] { (1, 1), (2, 2) })
            await _h.Runs.AddAsync(new ConnectorRun
            {
                ConnectorId = id, StartedAt = IngestHarness.Start.AddHours(hour), FinishedAt = IngestHarness.Start.AddHours(hour), Ingested = ingested
            });
        await _h.Uow.SaveChangesAsync();
        var handler = new ListConnectorRunsQueryHandler(_h.Connectors, _h.Runs);

        var runs = (await handler.Handle(new ListConnectorRunsQuery(id), default)).Value!;

        Assert.Equal([2, 1], runs.Select(r => r.Ingested));
        Assert.Equal(SetConnectorEnabledCommandHandler.NotFound, (await handler.Handle(new ListConnectorRunsQuery(9999), default)).Error);
    }
}
