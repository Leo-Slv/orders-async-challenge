using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

namespace OrderFlow.Core.Modules.Messaging;

public static class MessagingDependencyInjection
{
    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    public static IServiceCollection AddMessagingModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Read here, not when the connection is first used, so a bad setting stops the startup.
        services.AddSingleton(RabbitMqOptions.Read(configuration));
        services.AddSingleton<RabbitMqConnection>();

        return services;
    }

    /// <param name="builder">The health checks of the executable.</param>
    /// <param name="failureStatus">
    /// What the broker's absence means to the executable: <see cref="HealthStatus.Degraded"/> when it can
    /// still do useful work, <see cref="HealthStatus.Unhealthy"/> when it cannot.
    /// </param>
    public static IHealthChecksBuilder AddRabbitMqHealthCheck(
        this IHealthChecksBuilder builder,
        HealthStatus failureStatus) =>
        builder.AddCheck<RabbitMqHealthCheck>("rabbitmq", failureStatus, tags: [], HealthCheckTimeout);
}
