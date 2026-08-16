using DataWorkbench.Infrastructure.Database;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;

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

        return services;
    }
}
