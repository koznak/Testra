using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Testra.Application.Abstractions.Http;
using Testra.Application.Abstractions.Llm;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Abstractions.Security;
using Testra.Application.Abstractions.System;
using Testra.Infrastructure.Http;
using Testra.Infrastructure.Llm;
using Testra.Infrastructure.ImportExport;
using Testra.Infrastructure.Persistence;
using Testra.Infrastructure.Persistence.Repositories;
using Testra.Infrastructure.Security;
using Testra.Infrastructure.Platform;

namespace Testra.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? databasePath = null)
    {
        services.AddSingleton<IAppDataPathProvider, AppDataPathProvider>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ISecretProtector, LocalSecretProtector>();
        services.AddSingleton<IOAuthTokens, OAuthTokens>();

        services.AddDbContext<TestraDbContext>((sp, builder) =>
        {
            var paths = sp.GetRequiredService<IAppDataPathProvider>();
            var path = databasePath ?? paths.GetDatabasePath();
            builder.UseSqlite($"Data Source={path}");
        });

        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<IEnvironmentRepository, EnvironmentRepository>();
        services.AddScoped<IHistoryRepository, HistoryRepository>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<DatabaseInitializer>();

        services.AddSingleton<IOpenApiImporter, OpenApiImporter>();
        services.AddSingleton<IResponseContractValidator, ResponseContractValidator>();
        services.AddScoped<IPostmanMigration, PostmanMigration>();
        services.AddSingleton<ICollectionImporter, PostmanCollectionImporter>();
        services.AddSingleton<ICollectionExporter, PostmanCollectionExporter>();
        services.AddSingleton<IHttpRequestExecutor, HttpRequestExecutor>();
        services.AddSingleton<OpenAiCompatibleLanguageModelClient>();
        services.AddSingleton<ILanguageModelClient>(sp => sp.GetRequiredService<OpenAiCompatibleLanguageModelClient>());
        services.AddSingleton<IAiProvider>(sp => sp.GetRequiredService<OpenAiCompatibleLanguageModelClient>());

        // Model traffic must not inherit API cookies or follow a redirect with the prompt.
        services.AddHttpClient("Testra.Model", client =>
        {
            client.MaxResponseContentBufferSize = 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Testra/1.0");
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = global::System.Net.DecompressionMethods.All
        });

        AddRequestClient("Testra.Secure", validateSsl: true, followRedirects: true);
        AddRequestClient("Testra.Insecure", validateSsl: false, followRedirects: true);
        AddRequestClient("Testra.Secure.NoRedirects", validateSsl: true, followRedirects: false);
        AddRequestClient("Testra.Insecure.NoRedirects", validateSsl: false, followRedirects: false);

        return services;

        void AddRequestClient(string name, bool validateSsl, bool followRedirects)
        {
            services.AddHttpClient(name, client => client.DefaultRequestHeaders.UserAgent.ParseAdd("Testra/1.0"))
                .RemoveAllLoggers()
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
                {
                    AllowAutoRedirect = followRedirects,
                    AutomaticDecompression = global::System.Net.DecompressionMethods.All,
                    ServerCertificateCustomValidationCallback = validateSsl
                        ? null
                        : HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                });
        }
    }

    public static IServiceCollection AddTestraLogging(this IServiceCollection services, string? logsPath = null)
    {
        var pathProvider = new AppDataPathProvider();
        var logDir = logsPath ?? pathProvider.GetLogsPath();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(logDir, "testra-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(Log.Logger, dispose: true);
        });

        return services;
    }
}
