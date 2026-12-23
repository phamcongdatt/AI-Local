using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask;
using CleanArch.Domain.Common;
using CleanArch.Infrastructure.Ai;
using CleanArch.Infrastructure.BackgroundServices;
using CleanArch.Infrastructure.Connectors;
using CleanArch.Infrastructure.Extraction;
using CleanArch.Infrastructure.Options;
using CleanArch.Infrastructure.Persistence;
using CleanArch.Infrastructure.Search;
using CleanArch.Infrastructure.Storage;
using CleanArch.Infrastructure.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CleanArch.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("DefaultConnection"),
                sql => sql.EnableRetryOnFailure()));
        services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IDocumentTrashStore, DocumentTrashStore>();
        services.AddScoped<IChunkSearch, EfChunkSearch>();

        services.AddOptions<AiOptions>().BindConfiguration(AiOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ChunkingOptions>().BindConfiguration(ChunkingOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OcrOptions>().BindConfiguration(OcrOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton(AskRetryFrom(config));
        services.AddSingleton(new AskCompressionPolicy
        {
            Enabled = bool.TryParse(config[$"{AskCompressionPolicy.ConfigSection}:Enabled"], out var compress) && compress
        });
        services.AddOllamaAi();
        services.AddSingleton<IFileStore, LocalFileStore>();

        services.AddSingleton<IContentExtractor, PdfContentExtractor>();
        services.AddSingleton<IContentExtractor, DocxContentExtractor>();
        services.AddSingleton<IContentExtractor, XlsxContentExtractor>();
        services.AddSingleton<IContentExtractor, TextContentExtractor>();
        services.AddSingleton<IContentExtractor, ImageContentExtractor>();
        services.AddSingleton<IOcrService, TesseractOcrService>();
        services.AddSingleton<IChunker, TextChunker>();
        services.AddSingleton<IChunkEmbedder, ChunkEmbedder>();

        services.AddSingleton<IngestSignal>();
        services.AddSingleton<IIngestSignal>(sp => sp.GetRequiredService<IngestSignal>());
        services.AddHostedService<IngestWorker>();

        services.AddOptions<ConnectorSyncOptions>().BindConfiguration(ConnectorSyncOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IConnector, WatchFolderConnector>();
        services.AddHostedService<ConnectorSyncWorker>();
        services.AddHostedService<TrashPurgeWorker>();

        services.AddOptions<WebhookOptions>().BindConfiguration(WebhookOptions.SectionName)
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpClient(HttpWebhookSender.ClientName);
        services.AddSingleton<IWebhookSender, HttpWebhookSender>();

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database")
            .AddCheck<OllamaHealthCheck>("ollama");
        return services;
    }

    /// <summary>Đọc "Ask:Retry:*"; thiếu mục nào dùng mặc định (bật, 1 vòng thêm, tối đa 60 giây). Tắt nhanh bằng Ask__Retry__Enabled=false.</summary>
    private static AskRetryPolicy AskRetryFrom(IConfiguration config)
    {
        var s = config.GetSection(AskRetryPolicy.ConfigSection);
        var d = new AskRetryPolicy();
        return new AskRetryPolicy
        {
            Enabled = bool.TryParse(s["Enabled"], out var enabled) ? enabled : d.Enabled,
            MaxExtraRounds = int.TryParse(s["MaxExtraRounds"], out var rounds) ? Math.Clamp(rounds, 0, 3) : d.MaxExtraRounds,
            Budget = int.TryParse(s["BudgetSeconds"], out var seconds) ? TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 600)) : d.Budget,
            MinTermsToRetry = d.MinTermsToRetry,
            DecomposeEnabled = bool.TryParse(s["DecomposeEnabled"], out var decompose) ? decompose : d.DecomposeEnabled,
            MaxSubQuestions = int.TryParse(s["MaxSubQuestions"], out var subs) ? Math.Clamp(subs, 0, 4) : d.MaxSubQuestions,
            DecomposedContextChunks = d.DecomposedContextChunks,
            ChunksPerSubQuestion = d.ChunksPerSubQuestion,
            AgentEnabled = bool.TryParse(s["AgentEnabled"], out var agent) ? agent : d.AgentEnabled,
            AgentMaxSteps = int.TryParse(s["AgentMaxSteps"], out var steps) ? Math.Clamp(steps, 0, 4) : d.AgentMaxSteps
        };
    }
}
