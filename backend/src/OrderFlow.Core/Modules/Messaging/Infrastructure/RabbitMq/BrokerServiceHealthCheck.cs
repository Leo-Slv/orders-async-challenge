using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

internal sealed class BrokerServiceHealthCheck<TService>(TService service) : IHealthCheck
    where TService : BrokerService
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(service.IsOperational
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus));
}
