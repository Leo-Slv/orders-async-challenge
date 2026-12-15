using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

internal sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // The health check service turns exceptions and timeouts into the failure status.
        // WaitAsync makes the timeout real: closing a channel can outlive the token when the
        // broker does not answer.
        await ProbeAsync(cancellationToken).WaitAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }

    private async Task ProbeAsync(CancellationToken cancellationToken)
    {
        var current = await connection.GetAsync(cancellationToken);

        // Opening a channel needs an answer from the broker. IsOpen is not enough: it stays true
        // for a frozen broker until the heartbeats expire.
        await using var channel = await current.CreateChannelAsync(cancellationToken: cancellationToken);
    }
}
