using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace CleanArch.Infrastructure.Ai;

public static class AiServiceCollectionExtensions
{
    public const string HttpClientName = "ollama";

    /// <summary>Đăng ký IEmbedder, IChatModel chạy qua Ollama. Đổi model = đổi cấu hình "Ai".</summary>
    public static IServiceCollection AddOllamaAi(this IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName, (sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            http.BaseAddress = new Uri(o.Endpoint.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
        });

        services.AddSingleton<IChatClient>(sp => new OllamaApiClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
            sp.GetRequiredService<IOptions<AiOptions>>().Value.ChatModel));

        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp => new OllamaApiClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
            sp.GetRequiredService<IOptions<AiOptions>>().Value.EmbeddingModel));

        services.AddSingleton<IChatModel, OllamaChatModel>();
        services.AddSingleton<IEmbedder, OllamaEmbedder>();
        return services;
    }
}
