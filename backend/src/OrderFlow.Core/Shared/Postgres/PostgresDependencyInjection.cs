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

        return services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
    }

    public static IHealthChecksBuilder AddPostgresHealthCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<PostgresHealthCheck>("postgres", HealthStatus.Unhealthy, tags: [], HealthCheckTimeout);
}
