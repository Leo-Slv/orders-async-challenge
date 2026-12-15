using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace OrderFlow.Core.Shared.Postgres;

internal sealed class PostgresHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // The health check service turns exceptions and timeouts into the failure status.
        // WaitAsync makes the timeout real: name resolution and the driver's own cancellation
        // handshake can outlive the token when the server does not answer.
        await ProbeAsync(cancellationToken).WaitAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }

    private async Task ProbeAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT 1");
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
