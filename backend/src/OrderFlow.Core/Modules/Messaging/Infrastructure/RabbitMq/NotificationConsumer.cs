using Microsoft.Extensions.Logging;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// Delivers the messages of the order notifications queue to their handlers. A notification is only useful
/// right away, so one that fails is logged and discarded: the state of the orders is in the database.
/// </summary>
internal sealed class NotificationConsumer(
    RabbitMqConnection connection,
    RabbitMqTopology topology,
    DeliveryPolicy policy,
    IServiceProvider services,
    ILogger<NotificationConsumer> logger) : QueueConsumer(policy, services, logger)
{
    private const ushort Concurrency = 10;

    protected override async Task RunSessionAsync(CancellationToken stoppingToken)
    {
        var current = await connection.GetAsync(stoppingToken);
        var channel = await OpenChannelAsync(current, Concurrency, stoppingToken);
        try
        {
            await topology.DeclareNotificationsAsync(channel, stoppingToken);

            await ConsumeAsync(
                new Subscription(this, channel, DiscardAsync),
                RabbitMqTopology.OrderNotificationsQueue,
                stoppingToken);
        }
        finally
        {
            await channel.CloseQuietlyAsync();
        }
    }

    private Task DiscardAsync(
        Subscription subscription,
        Delivery delivery,
        Exception failure,
        CancellationToken cancellationToken)
    {
        Logger.LogWarning(
            failure, "Notification {MessageId} failed and was discarded.", delivery.Properties.MessageId);

        return subscription.AcknowledgeAsync(delivery.Tag);
    }
}
