using Microsoft.Extensions.Logging;
using OrderFlow.Core.Modules.Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// Delivers the messages of the order processing queue to their handlers. A message is acknowledged only
/// after it was handled, or after the broker confirmed its copy in a retry queue or in the failed queue.
/// </summary>
internal sealed class MessageConsumer(
    RabbitMqConnection connection,
    RabbitMqTopology topology,
    DeliveryPolicy policy,
    ConsumerOptions options,
    IServiceProvider services,
    TimeProvider clock,
    ILogger<MessageConsumer> logger) : QueueConsumer(policy, services, logger)
{
    private const string AttemptsExhausted = "attempts_exhausted";

    protected override async Task RunSessionAsync(CancellationToken stoppingToken)
    {
        var current = await connection.GetAsync(stoppingToken);
        var publishing = await current.CreatePublishingChannelAsync(stoppingToken);
        IChannel? consuming = null;
        try
        {
            await topology.DeclareAsync(publishing, stoppingToken);
            consuming = await OpenChannelAsync(current, options.Concurrency, stoppingToken);

            var subscription = new Subscription(this, consuming, (source, delivery, failure, cancellationToken) =>
                HandleFailureAsync(source, publishing, delivery, failure, cancellationToken));
            // Without this channel, failed messages would have nowhere to go.
            publishing.ChannelShutdownAsync += (_, _) => subscription.EndAsync();

            await ConsumeAsync(subscription, RabbitMqTopology.OrderProcessingQueue, stoppingToken);
        }
        finally
        {
            if (consuming is not null)
            {
                await consuming.CloseQuietlyAsync();
            }

            await publishing.CloseQuietlyAsync();
        }
    }

    private async Task HandleFailureAsync(
        Subscription subscription,
        IChannel publishing,
        Delivery delivery,
        Exception failure,
        CancellationToken cancellationToken)
    {
        if (await TransferAsync(publishing, delivery, failure) is not { } transferFailure)
        {
            await subscription.AcknowledgeAsync(delivery.Tag);
            return;
        }

        await Task.Delay(Policy.TransferFailurePause, cancellationToken)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await subscription.ReturnAsync(delivery.Tag);
        if (transferFailure is PublishReturnException)
        {
            // The queue is gone. Only a new session creates it again.
            await subscription.EndAsync();
        }
    }

    /// <summary>Moves a copy of the message to the next queue. The original is still unacknowledged.</summary>
    /// <returns>Null when the broker confirmed the copy.</returns>
    private async Task<Exception?> TransferAsync(IChannel publishing, Delivery delivery, Exception failure)
    {
        var attempt = DeliveryCopy.GetAttempt(delivery.Properties);
        var permanent = failure as PermanentMessageException;
        var retryQueue = permanent is null ? topology.GetRetryQueue(attempt) : null;
        var queue = retryQueue ?? RabbitMqTopology.FailedQueue;
        Logger.Log(
            retryQueue is null ? LogLevel.Error : LogLevel.Warning,
            failure,
            "Attempt {Attempt} to process message {MessageId} failed. It goes to {Queue}.",
            attempt,
            delivery.Properties.MessageId,
            queue);

        try
        {
            var properties = retryQueue is not null
                ? DeliveryCopy.ForRetry(delivery.Properties, attempt + 1)
                : DeliveryCopy.ForFailure(
                    delivery.Properties, attempt, permanent?.Reason ?? AttemptsExhausted, failure, clock.GetUtcNow());
            using var timeout = new CancellationTokenSource(Policy.PublishTimeout);
            await publishing.BasicPublishAsync(
                RabbitMqTopology.DefaultExchange, queue, mandatory: true, properties, delivery.Body, timeout.Token);

            return null;
        }
        catch (Exception exception)
        {
            Logger.LogWarning(
                exception,
                "Message {MessageId} could not be moved to {Queue}, so it returns to its own queue.",
                delivery.Properties.MessageId,
                queue);

            return exception;
        }
    }
}
