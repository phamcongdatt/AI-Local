using CleanArch.Application.Common.Behaviors;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CleanArch.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(c => c.RegisterServicesFromAssembly(assembly));
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<UseCases.Search.HybridSearchService>();
        services.AddScoped<UseCases.Ask.ContextCompressor>();
        services.AddScoped<UseCases.Audit.AuditRecorder>();
        services.AddScoped<UseCases.Folders.FolderService>();
        return services;
    }
}
