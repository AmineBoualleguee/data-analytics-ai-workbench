using DataWorkbench.Application.Ai;
using DataWorkbench.Application.Cleaning;
using DataWorkbench.Application.Ingestion;
using DataWorkbench.Application.Profiling;
using DataWorkbench.Application.Querying;
using DataWorkbench.Application.Sessions;
using DataWorkbench.Infrastructure.Ai;
using DataWorkbench.Infrastructure.Cleaning;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.Infrastructure.Ingestion;
using DataWorkbench.Infrastructure.Profiling;
using DataWorkbench.Infrastructure.Querying;
using DataWorkbench.Infrastructure.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Npgsql;
using Polly;

namespace DataWorkbench.Infrastructure;

/// <summary>
/// Composition of the Infrastructure layer. The Web layer calls
/// <see cref="AddInfrastructure"/> once; nothing else in the app news up an adapter.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Two data sources, two pools, built from the two connection strings. They are
        // never interchangeable: the query path depends on AnalystDataSource, the DDL
        // path on OwnerDataSource, and the types keep them apart.
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var builder = new NpgsqlDataSourceBuilder(options.OwnerConnectionString)
            {
                ConnectionStringBuilder =
                {
                    MaxPoolSize = options.OwnerMaxPoolSize,
                    ApplicationName = "dataworkbench-owner",
                },
            };
            return new OwnerDataSource(builder.Build());
        });

        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            var builder = new NpgsqlDataSourceBuilder(options.AnalystConnectionString)
            {
                ConnectionStringBuilder =
                {
                    MaxPoolSize = options.AnalystMaxPoolSize,
                    ApplicationName = "dataworkbench-analyst",
                },
            };
            return new AnalystDataSource(builder.Build());
        });

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>(
                name: "postgres",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready"]);

        // Ingestion pipeline.
        services.AddOptions<IngestionOptions>()
            .Bind(configuration.GetSection("Ingestion"))
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<IngestionOptions>>().Value);
        services.AddScoped<ITableLoader, PostgresTableLoader>();
        services.AddScoped<IIngestionService, IngestionService>();
        services.AddScoped<ISessionRepository, PostgresSessionRepository>();
        services.AddScoped<IProfiler, PostgresProfiler>();

        // The cleaning workbench is also the version ledger; one instance behind both ports.
        services.AddScoped<PostgresCleaningWorkbench>();
        services.AddScoped<ICleaningWorkbench>(sp => sp.GetRequiredService<PostgresCleaningWorkbench>());
        services.AddScoped<IVersionLedger>(sp => sp.GetRequiredService<PostgresCleaningWorkbench>());

        // Read-only query path: bounded, timed, analyst-only.
        services.AddOptions<QueryExecutionOptions>().Bind(configuration.GetSection("Query")).ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<QueryExecutionOptions>>().Value);
        services.AddScoped<IReadOnlyQueryExecutor, ReadOnlyQueryExecutor>();
        services.AddScoped<IDatasetContextProvider, PostgresDatasetContextProvider>();
        services.AddScoped<IAnswerService, AnswerService>();
        services.AddSingleton<Application.Reporting.IReportBuilder, Reporting.HtmlReportBuilder>();

        // Ollama: the model's one job is question -> SQL. Its output is untrusted.
        services.AddOptions<OllamaOptions>()
            .Bind(configuration.GetSection(OllamaOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<OllamaOptions>>().Value);

        services.AddHttpClient<OllamaClient>((sp, http) =>
        {
            var ollama = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            http.BaseAddress = new Uri(ollama.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(ollama.TimeoutSeconds);
        }).AddResilienceHandler("ollama", builder =>
            // The default ShouldHandle retries 5xx/408/HttpRequestException but not 404,
            // so a missing model (404) is never retried — it surfaces immediately.
            builder.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Constant,
                Delay = TimeSpan.FromMilliseconds(500),
                UseJitter = true,
            }));

        services.AddScoped<ISqlGenerator, OllamaSqlGenerator>();
        services.AddHealthChecks().AddCheck<OllamaHealthCheck>("ollama", tags: ["ready"]);

        // Create the app schema on startup.
        services.AddHostedService<DatabaseInitializer>();

        return services;
    }
}
