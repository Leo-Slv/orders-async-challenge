using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// The exchange and the queues of the application. The arguments of a queue cannot change after it is
/// created: another value needs another name. See ADRs 0008 and 0011.
/// </summary>
internal sealed class RabbitMqTopology(DeliveryPolicy policy)
{
    public const string EventsExchange = "orderflow.events";
    public const string OrderProcessingQueue = "orderflow.order-processing";
    public const string FailedQueue = $"{OrderProcessingQueue}.failed";

    /// <summary>What the API tells the browsers. A queue of its own, so that neither delays the other.</summary>
    public const string OrderNotificationsQueue = "orderflow.order-notifications";

    /// <summary>The exchange that delivers straight to the queue named by the routing key.</summary>
    public const string DefaultExchange = "";

    private const string OrderCreatedKey = "orders.order-created";
    private const string OrderStatusChangedKey = "orders.order-status-changed";

    /// <summary>Deliveries interrupted by a lost connection before the broker gives the message up.</summary>
    private const int DeliveryLimit = 20;

    private const int NoDeliveryLimit = -1;

    /// <summary>After this, the browsers have already read the new status by themselves.</summary>
    private static readonly TimeSpan NotificationLifetime = TimeSpan.FromMinutes(1);

    /// <returns>Null when the event has no route.</returns>
    public static string? GetRoutingKey(string eventType) => eventType switch
    {
        OrderCreated.EventName => OrderCreatedKey,
        OrderStatusChanged.EventName => OrderStatusChangedKey,
        _ => null,
    };

    /// <param name="failedAttempt">The attempt that has just failed, starting at 1.</param>
    /// <returns>Null when no attempt is left.</returns>
    public string? GetRetryQueue(int failedAttempt) =>
        failedAttempt < policy.MaxAttempts ? RetryQueueName(policy.RetryDelays[failedAttempt - 1]) : null;

    /// <summary>
    /// Creates what is missing. Every destination exists before the queue that depends on it. The
    /// notifications queue is included because, without a destination, the events would stay in the outbox
    /// until the API started for the first time.
    /// </summary>
    public async Task DeclareAsync(IChannel channel, CancellationToken cancellationToken)
    {
        // The broker would apply a limit of 20 by itself and, as this queue has no dead-letter destination,
        // discard a message whose delivery was interrupted more than that.
        var failed = new Dictionary<string, object?> { ["x-delivery-limit"] = NoDeliveryLimit };
        await DeclareQueueAsync(channel, FailedQueue, failed, cancellationToken);

        // Without a destination, the broker would discard the message when it reaches the limit.
        var processing = DeadLetterTo(FailedQueue);
        processing["x-delivery-limit"] = DeliveryLimit;
        await DeclareQueueAsync(channel, OrderProcessingQueue, processing, cancellationToken);

        // One queue per delay: messages only expire when they reach the front of the queue.
        foreach (var delay in policy.RetryDelays)
        {
            var retry = DeadLetterTo(OrderProcessingQueue);
            retry["x-message-ttl"] = (long)delay.TotalMilliseconds;
            await DeclareQueueAsync(channel, RetryQueueName(delay), retry, cancellationToken);
        }

        await DeclareNotificationsAsync(channel, cancellationToken);
        await channel.QueueBindAsync(
            OrderProcessingQueue, EventsExchange, OrderCreatedKey, cancellationToken: cancellationToken);
    }

    /// <summary>Creates only the exchange and the notifications queue, if missing.</summary>
    public async Task DeclareNotificationsAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            EventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        // Without a dead-letter destination, the broker discards the expired notifications.
        var notifications = new Dictionary<string, object?>
        {
            ["x-message-ttl"] = (long)NotificationLifetime.TotalMilliseconds,
        };
        await DeclareQueueAsync(channel, OrderNotificationsQueue, notifications, cancellationToken);
        await channel.QueueBindAsync(
            OrderNotificationsQueue, EventsExchange, OrderStatusChangedKey, cancellationToken: cancellationToken);
    }

    // With at-least-once, the message only leaves the queue after the destination confirms it.
    // That strategy requires reject-publish.
    private static Dictionary<string, object?> DeadLetterTo(string queue) => new()
    {
        ["x-dead-letter-exchange"] = DefaultExchange,
        ["x-dead-letter-routing-key"] = queue,
        ["x-dead-letter-strategy"] = "at-least-once",
        ["x-overflow"] = "reject-publish",
    };

    private static Task DeclareQueueAsync(
        IChannel channel,
        string name,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        arguments["x-queue-type"] = "quorum";

        return channel.QueueDeclareAsync(
            name, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: cancellationToken);
    }

    private static string RetryQueueName(TimeSpan delay) => $"{OrderProcessingQueue}.retry." + delay switch
    {
        { TotalSeconds: < 1 } => $"{delay.TotalMilliseconds:0}ms",
        { TotalMinutes: < 1 } => $"{delay.TotalSeconds:0}s",
        _ => $"{delay.TotalMinutes:0}m",
    };
}
