using CleanArch.Application.Interfaces;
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
}
