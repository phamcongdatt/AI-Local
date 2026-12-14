using System.Text.Json;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Connectors;
using CleanArch.Application.UseCases.Connectors.Commands;
using CleanArch.Application.UseCases.Connectors.Queries;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;
using CleanArch.UnitTests.Documents;

namespace CleanArch.UnitTests.Connectors;

public sealed class RestConnectorTests : IDisposable
{
    private const string ApiKey = "khoa-bi-mat-cua-he-thong-ngoai";

    private readonly IngestHarness _h = new();
    private readonly FakeWebhook _webhook = new();

    public void Dispose() => _h.Dispose();

    private sealed class FakeWebhook : IWebhookSender
    {
        public List<(string Url, string Json)> Sent { get; } = [];

        public Task<Result<bool>> SendAsync(string url, object payload, CancellationToken ct = default)
        {
            Sent.Add((url, JsonSerializer.Serialize(payload)));
            return Task.FromResult(Result<bool>.Success(true));
        }
    }

    private async Task<long> AddRest(string? configJson, bool enabled = true, ConnectorType type = ConnectorType.Rest)
    {
        var c = new Connector { Name = "erp", Type = type, ConfigJson = configJson, IsEnabled = enabled };
        await _h.Connectors.AddAsync(c);
        await _h.Uow.SaveChangesAsync();
        return c.Id;
    }

    private static string Config(string? webhookUrl = null) => JsonSerializer.Serialize(new
    {
        apiKeyHash = RestConnectorConfig.HashApiKey(ApiKey),
        webhookUrl
    });

    private Task<Result<long>> Auth(long id, string? key) =>
        new AuthenticateConnectorApiKeyQueryHandler(_h.Connectors).Handle(new AuthenticateConnectorApiKeyQuery(id, key), default);

    private NotifyDocumentProcessedCommandHandler Notify() => new(_h.Jobs, _h.Documents, _h.Connectors, _webhook);

    private async Task<long> UploadAndProcess(long connectorId)
    {
        await _h.Upload().Handle(new UploadDocumentCommand("a.txt",
            new MemoryStream("nội dung"u8.ToArray()), ConnectorId: connectorId, ExternalId: "PO-1"), default);
        var jobId = (await _h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value!.Value;
        await _h.Process().Handle(new ProcessIngestJobCommand(jobId), default);
        return jobId;
    }

    [Fact]
    public async Task Auth_ValidKey_ReturnsConnectorId()
    {
        var id = await AddRest(Config());

        var r = await Auth(id, ApiKey);

        Assert.True(r.IsSuccess);
        Assert.Equal(id, r.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sai-khoa")]
    public async Task Auth_MissingOrWrongKey_IsRejected(string? key)
    {
        var id = await AddRest(Config());

        Assert.False((await Auth(id, key)).IsSuccess);
    }

    [Fact]
    public async Task Auth_DisabledWrongTypeNoHashOrUnknownConnector_AreRejectedWithSameMessage()
    {
        var disabled = await AddRest(Config(), enabled: false);
        var wrongType = await AddRest(Config(), type: ConnectorType.WatchFolder);
        var noHash = await AddRest("{}");
        var noConfig = await AddRest(null);

        var errors = new[] { disabled, wrongType, noHash, noConfig, 9999 }
            .Select(id => Auth(id, ApiKey).Result.Error).Distinct().ToList();

        Assert.Single(errors);
        Assert.NotNull(errors[0]);
    }

    [Fact]
    public async Task Notify_AfterDone_PostsStatusToConfiguredUrl()
    {
        var id = await AddRest(Config("https://erp.local/hook"));
        var jobId = await UploadAndProcess(id);

        var r = await Notify().Handle(new NotifyDocumentProcessedCommand(jobId), default);

        Assert.True(r.Value);
        var (url, json) = Assert.Single(_webhook.Sent);
        Assert.Equal("https://erp.local/hook", url);
        Assert.Contains("\"status\":\"done\"", json);
        Assert.Contains("\"externalId\":\"PO-1\"", json);
    }

    [Fact]
    public async Task Notify_WithoutWebhookUrl_SendsNothing()
    {
        var id = await AddRest(Config());
        var jobId = await UploadAndProcess(id);

        var r = await Notify().Handle(new NotifyDocumentProcessedCommand(jobId), default);

        Assert.False(r.Value);
        Assert.Empty(_webhook.Sent);
    }

    [Fact]
    public async Task Notify_JobNotFinished_SendsNothing()
    {
        var id = await AddRest(Config("https://erp.local/hook"));
        await _h.Upload().Handle(new UploadDocumentCommand("a.txt", new MemoryStream("x"u8.ToArray()), ConnectorId: id), default);
        var jobId = (await _h.Claim().Handle(new ClaimNextIngestJobCommand(), default)).Value!.Value; // đang Processing

        var r = await Notify().Handle(new NotifyDocumentProcessedCommand(jobId), default);

        Assert.False(r.Value);
        Assert.Empty(_webhook.Sent);
    }

    [Fact]
    public async Task Notify_ManualConnectorDocument_SendsNothing()
    {
        var jobId = await UploadAndProcess(Connector.ManualId);

        var r = await Notify().Handle(new NotifyDocumentProcessedCommand(jobId), default);

        Assert.False(r.Value);
        Assert.Empty(_webhook.Sent);
    }
}
