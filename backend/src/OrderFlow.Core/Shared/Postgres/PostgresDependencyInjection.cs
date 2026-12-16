using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace OrderFlow.Core.Shared.Postgres;

public static class PostgresDependencyInjection
{
    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    internal static IServiceCollection AddPostgres(this IServiceCollection services, IConfiguration configuration)
    {
        // Read here, not when the data source is first used, so a bad setting stops the startup.
        var connectionString = PostgresConnectionString.Read(configuration);

        return services.AddSingleton(_ => CreateDataSource(connectionString));
    }

    private static NpgsqlDataSource CreateDataSource(string connectionString)
    {
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        // A command outside any operation, such as the periodic search of the relay, would be a trace of its own.
        builder.ConfigureTracing(tracing => tracing
            .ConfigureCommandFilter(_ => Activity.Current is not null)
            .ConfigureBatchFilter(_ => Activity.Current is not null)
            .EnablePhysicalOpenTracing(false));

        return builder.Build();
    }

    public static IHealthChecksBuilder AddPostgresHealthCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<PostgresHealthCheck>("postgres", HealthStatus.Unhealthy, tags: [], HealthCheckTimeout);
}
