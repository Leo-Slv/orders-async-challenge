using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Trace;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Messaging.Infrastructure;
using OrderFlow.Core.Modules.Messaging.Infrastructure.Outbox;
using OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging;

public static class MessagingDependencyInjection
{
    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Registers the connection to the broker. It neither publishes nor consumes anything.</summary>
    public static IServiceCollection AddMessagingModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Read here, not when the connection is first used, so a bad setting stops the startup.
        services.AddSingleton(RabbitMqOptions.Read(configuration));
        services.AddSingleton<RabbitMqConnection>();

        return services;
    }

    /// <summary>Publishes the messages of the outbox while the host runs.</summary>
    public static IServiceCollection AddOutboxRelay(this IServiceCollection services) =>
        services.AddBrokerService<OutboxRelay>();

    /// <summary>Consumes the order processing queue while the host runs.</summary>
    public static IServiceCollection AddMessageConsumer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(ConsumerOptions.Read(configuration));
        services.TryAddSingleton(TimeProvider.System);

        return services.AddBrokerService<MessageConsumer>();
    }

    /// <summary>
    /// Consumes the order notifications queue while the host runs. A notification that fails is discarded.
    /// </summary>
    public static IServiceCollection AddNotificationConsumer(this IServiceCollection services) =>
        services.AddBrokerService<NotificationConsumer>();

    /// <summary>
    /// Chooses who handles the messages of a type. There is one instance for all deliveries, so it must
    /// create its own scopes.
    /// </summary>
    public static IServiceCollection AddMessageHandler<THandler>(this IServiceCollection services, string eventType)
        where THandler : class, IMessageHandler =>
        services.AddKeyedSingleton<IMessageHandler, THandler>(eventType);

    /// <param name="builder">The health checks of the executable.</param>
    /// <param name="failureStatus">
    /// What the broker's absence means to the executable: <see cref="HealthStatus.Degraded"/> when it can
    /// still do useful work, <see cref="HealthStatus.Unhealthy"/> when it cannot.
    /// </param>
    public static IHealthChecksBuilder AddRabbitMqHealthCheck(
        this IHealthChecksBuilder builder,
        HealthStatus failureStatus) =>
        builder.AddCheck<RabbitMqHealthCheck>("rabbitmq", failureStatus, tags: [], HealthCheckTimeout);

    /// <summary>Requires <see cref="AddMessageConsumer"/>.</summary>
    public static IHealthChecksBuilder AddMessageConsumerHealthCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<BrokerServiceHealthCheck<MessageConsumer>>("order-consumer", HealthStatus.Unhealthy);

    /// <summary>
    /// Requires <see cref="AddNotificationConsumer"/>. Without it, only the notifications are lost: the
    /// browsers also read the orders periodically.
    /// </summary>
    public static IHealthChecksBuilder AddNotificationConsumerHealthCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<BrokerServiceHealthCheck<NotificationConsumer>>("order-notifications", HealthStatus.Degraded);

    /// <summary>Requires <see cref="AddOutboxRelay"/>.</summary>
    public static IHealthChecksBuilder AddOutboxRelayHealthCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<BrokerServiceHealthCheck<OutboxRelay>>("outbox-relay", HealthStatus.Unhealthy);

    /// <summary>Traces each message from the outbox to its handler. The client carries the context between them.</summary>
    public static TracerProviderBuilder AddMessagingInstrumentation(this TracerProviderBuilder tracing) =>
        tracing.AddSource(
            MessagingTracing.SourceName,
            RabbitMQActivitySource.PublisherSourceName,
            RabbitMQActivitySource.SubscriberSourceName);

    private static IServiceCollection AddBrokerService<TService>(this IServiceCollection services)
        where TService : BrokerService
    {
        services.TryAddSingleton<DeliveryPolicy>();
        services.TryAddSingleton<RabbitMqTopology>();
        // The health check must see the same instance that the host runs.
        services.AddSingleton<TService>();

        return services.AddHostedService(provider => provider.GetRequiredService<TService>());
    }
}
