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

public sealed class ConnectorAdminTests : IDisposable
{
    private readonly IngestHarness _h = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "kv-admin-" + Guid.NewGuid().ToString("N"));

    public ConnectorAdminTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        _h.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private IConnector[] Implementations =>
        [new WatchFolderConnector(TimeProvider.System, NullLogger<WatchFolderConnector>.Instance)];

    private CreateConnectorCommandHandler Create() => new(_h.Connectors, _h.Uow, Implementations);

    private static string FolderConfig(string path) => JsonSerializer.Serialize(new { path });

    [Fact]
    public async Task CreateRest_ReturnsKeyOnce_AndStoresOnlyItsHash()
    {
        var r = await Create().Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest, WebhookUrl: "https://erp.local/hook"), default);

        Assert.True(r.IsSuccess);
        var apiKey = r.Value!.ApiKey!;
        var stored = await _h.Connectors.FirstOrDefaultAsync(c => c.Id == r.Value.Id, c => c.ConfigJson);
        Assert.DoesNotContain(apiKey, stored);
        Assert.Equal(RestConnectorConfig.HashApiKey(apiKey), RestConnectorConfig.TryParse(stored)!.ApiKeyHash);

        var auth = await new AuthenticateConnectorApiKeyQueryHandler(_h.Connectors)
            .Handle(new AuthenticateConnectorApiKeyQuery(r.Value.Id, apiKey), default);
        Assert.True(auth.IsSuccess);
    }

    [Fact]
    public async Task CreateWatchFolder_WithValidFolder_Succeeds_WithoutApiKey()
    {
        var r = await Create().Handle(new CreateConnectorCommand("Inbox", ConnectorType.WatchFolder, FolderConfig(_folder)), default);

        Assert.True(r.IsSuccess);
        Assert.Null(r.Value!.ApiKey);
    }

    [Fact]
    public async Task CreateWatchFolder_WithMissingFolder_IsRejectedAndNothingSaved()
    {
        var r = await Create().Handle(
            new CreateConnectorCommand("Inbox", ConnectorType.WatchFolder, FolderConfig(Path.Combine(_folder, "khong-co"))), default);

        Assert.False(r.IsSuccess);
        Assert.Equal(1, await _h.Connectors.CountAsync()); // chỉ còn dòng Manual seed sẵn
    }

    [Fact]
    public async Task CreateUnsupportedType_IsRejected()
    {
        var r = await Create().Handle(new CreateConnectorCommand("Mail", ConnectorType.Imap, "{}"), default);

        Assert.False(r.IsSuccess);
    }

    [Theory]
    [InlineData("", ConnectorType.Rest, null)]
    [InlineData("ok", ConnectorType.Manual, null)]
    [InlineData("ok", ConnectorType.Rest, "ftp://x")]
    [InlineData("ok", ConnectorType.Rest, "khong-phai-url")]
    public void Validator_RejectsBadInput(string name, ConnectorType type, string? webhook) =>
        Assert.False(new CreateConnectorCommandValidator().Validate(new CreateConnectorCommand(name, type, WebhookUrl: webhook)).IsValid);

    [Fact]
    public async Task Rotate_InvalidatesOldKey_AndKeepsWebhookUrl()
    {
        var created = (await Create().Handle(
            new CreateConnectorCommand("ERP", ConnectorType.Rest, WebhookUrl: "https://erp.local/hook"), default)).Value!;

        var rotated = await new RotateConnectorApiKeyCommandHandler(_h.Connectors, _h.Uow)
            .Handle(new RotateConnectorApiKeyCommand(created.Id), default);

        var auth = new AuthenticateConnectorApiKeyQueryHandler(_h.Connectors);
        Assert.False((await auth.Handle(new AuthenticateConnectorApiKeyQuery(created.Id, created.ApiKey), default)).IsSuccess);
        Assert.True((await auth.Handle(new AuthenticateConnectorApiKeyQuery(created.Id, rotated.Value), default)).IsSuccess);
        var stored = await _h.Connectors.FirstOrDefaultAsync(c => c.Id == created.Id, c => c.ConfigJson);
        Assert.Equal("https://erp.local/hook", RestConnectorConfig.TryParse(stored)!.WebhookUrl);
    }

    [Fact]
    public async Task Rotate_NonRestConnector_Fails()
    {
        var id = (await Create().Handle(new CreateConnectorCommand("Inbox", ConnectorType.WatchFolder, FolderConfig(_folder)), default)).Value!.Id;

        var r = await new RotateConnectorApiKeyCommandHandler(_h.Connectors, _h.Uow).Handle(new RotateConnectorApiKeyCommand(id), default);

        Assert.False(r.IsSuccess);
    }

    [Fact]
    public async Task SetEnabled_TogglesConnector_ButNeverManual()
    {
        var id = (await Create().Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest), default)).Value!.Id;
        var handler = new SetConnectorEnabledCommandHandler(_h.Connectors, _h.Uow);

        Assert.True((await handler.Handle(new SetConnectorEnabledCommand(id, false), default)).IsSuccess);
        Assert.False(await _h.Connectors.AnyAsync(c => c.Id == id && c.IsEnabled));
        Assert.False((await handler.Handle(new SetConnectorEnabledCommand(Connector.ManualId, false), default)).IsSuccess);
        Assert.Equal(SetConnectorEnabledCommandHandler.NotFound,
            (await handler.Handle(new SetConnectorEnabledCommand(9999, true), default)).Error);
    }

    [Fact]
    public async Task List_NeverExposesRestConfigOrHash()
    {
        await Create().Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest, WebhookUrl: "https://erp.local/hook"), default);
        await Create().Handle(new CreateConnectorCommand("Inbox", ConnectorType.WatchFolder, FolderConfig(_folder)), default);

        var list = (await new ListConnectorsQueryHandler(_h.Connectors).Handle(new ListConnectorsQuery(), default)).Value!;

        var rest = list.Single(c => c.Type == ConnectorType.Rest);
        Assert.Null(rest.ConfigJson);
        Assert.True(rest.HasApiKey);
        Assert.Equal("https://erp.local/hook", rest.WebhookUrl);
        Assert.NotNull(list.Single(c => c.Type == ConnectorType.WatchFolder).ConfigJson);
    }

    [Fact]
    public async Task Test_ReportsPerType_AndNotFound()
    {
        var restId = (await Create().Handle(new CreateConnectorCommand("ERP", ConnectorType.Rest), default)).Value!.Id;
        var folderId = (await Create().Handle(new CreateConnectorCommand("Inbox", ConnectorType.WatchFolder, FolderConfig(_folder)), default)).Value!.Id;
        var handler = new TestConnectorCommandHandler(_h.Connectors, Implementations);

        Assert.True((await handler.Handle(new TestConnectorCommand(restId), default)).IsSuccess);
        Assert.True((await handler.Handle(new TestConnectorCommand(folderId), default)).IsSuccess);

        Directory.Delete(_folder); // thư mục biến mất sau khi tạo → thử kết nối phải báo lỗi
        Assert.False((await handler.Handle(new TestConnectorCommand(folderId), default)).IsSuccess);
        Directory.CreateDirectory(_folder);

        Assert.Equal(SetConnectorEnabledCommandHandler.NotFound, (await handler.Handle(new TestConnectorCommand(9999), default)).Error);
    }
}
