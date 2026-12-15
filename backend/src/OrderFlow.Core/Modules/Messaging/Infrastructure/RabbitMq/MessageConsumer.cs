using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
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
    ILogger<MessageConsumer> logger) : BrokerService(logger)
{
    private const string AttemptsExhausted = "attempts_exhausted";

    // How long a session waits for the handlers it interrupted to return their messages.
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UnsubscribeLimit = TimeSpan.FromSeconds(2);

    private volatile bool _subscribed;

    private DeliveryPolicy Policy => policy;

    private ILogger Logger => logger;

    public override bool IsOperational => _subscribed;

    protected override async Task RunSessionAsync(CancellationToken stoppingToken)
    {
        var current = await connection.GetAsync(stoppingToken);
        var publishing = await current.CreatePublishingChannelAsync(stoppingToken);
        IChannel? consuming = null;
        try
        {
            await topology.DeclareAsync(publishing, stoppingToken);
            consuming = await current.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: false,
                    publisherConfirmationTrackingEnabled: false,
                    consumerDispatchConcurrency: options.Concurrency),
                stoppingToken);
            await consuming.BasicQosAsync(
                prefetchSize: 0, prefetchCount: options.Concurrency, global: false, stoppingToken);

            await ConsumeAsync(new Subscription(this, consuming, publishing), stoppingToken);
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

    private async Task ConsumeAsync(Subscription subscription, CancellationToken stoppingToken)
    {
        var channel = subscription.Channel;
        var tag = await channel.BasicConsumeAsync(
            RabbitMqTopology.OrderProcessingQueue, autoAck: false, subscription, stoppingToken);
        try
        {
            _subscribed = true;
            LogWorking();
            await subscription.Ended.WaitAsync(stoppingToken);

            throw new InvalidOperationException("The subscription was lost.");
        }
        finally
        {
            _subscribed = false;
            if (channel.IsOpen)
            {
                // First, or the broker would deliver the returned messages to this same consumer.
                await Task.Run(() => channel.BasicCancelAsync(tag))
                    .WaitAsync(UnsubscribeLimit)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            await subscription.DrainAsync(DrainLimit);
        }
    }

    private async Task HandleAsync(Subscription subscription, Delivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            var message = MessageEnvelope.Read(delivery.Body);
            var handler = services.GetKeyedService<IMessageHandler>(message.EventType)
                ?? throw new PermanentMessageException(
                    "unknown_event_type", "No handler is registered for the type of the message.");

            await handler.HandleAsync(message, cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // Not a failure: the message goes back as it came and is resumed by whoever receives it.
            await subscription.ReturnAsync(delivery.Tag);
            return;
        }
        catch (Exception exception)
        {
            if (await TransferAsync(subscription, delivery, exception) is { } transferFailure)
            {
                await Task.Delay(policy.TransferFailurePause, cancellationToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await subscription.ReturnAsync(delivery.Tag);
                if (transferFailure is PublishReturnException)
                {
                    // The queue is gone. Only a new session creates it again.
                    await subscription.EndAsync();
                }

                return;
            }
        }

        await subscription.AcknowledgeAsync(delivery.Tag);
    }

    /// <summary>Moves a copy of the message to the next queue. The original is still unacknowledged.</summary>
    /// <returns>Null when the broker confirmed the copy.</returns>
    private async Task<Exception?> TransferAsync(Subscription subscription, Delivery delivery, Exception failure)
    {
        var attempt = DeliveryCopy.GetAttempt(delivery.Properties);
        var permanent = failure as PermanentMessageException;
        var retryQueue = permanent is null ? topology.GetRetryQueue(attempt) : null;
        var queue = retryQueue ?? RabbitMqTopology.FailedQueue;
        logger.Log(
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
            using var timeout = new CancellationTokenSource(policy.PublishTimeout);
            await subscription.Publishing.BasicPublishAsync(
                RabbitMqTopology.DefaultExchange, queue, mandatory: true, properties, delivery.Body, timeout.Token);

            return null;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Message {MessageId} could not be moved to {Queue}, so it returns to its own queue.",
                delivery.Properties.MessageId,
                queue);

            return exception;
        }
    }

    private sealed record Delivery(ulong Tag, IReadOnlyBasicProperties Properties, byte[] Body);

    /// <summary>One consumer on the broker, with the messages it has not settled yet.</summary>
    private sealed class Subscription : AsyncDefaultBasicConsumer
    {
        private readonly MessageConsumer _owner;
        private readonly CancellationTokenSource _interrupting = new();
        private readonly ConcurrentDictionary<ulong, Task> _handling = new();
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Subscription(MessageConsumer owner, IChannel consuming, IChannel publishing)
            : base(consuming)
        {
            _owner = owner;
            Publishing = publishing;
            // Without this channel, failed messages would have nowhere to go.
            publishing.ChannelShutdownAsync += (_, _) => EndAsync();
        }

        public IChannel Publishing { get; }

        /// <summary>Completes when no more messages will arrive, whatever the reason.</summary>
        public Task Ended => _ended.Task;

        public override async Task HandleBasicDeliverAsync(
            string consumerTag,
            ulong deliveryTag,
            bool redelivered,
            string exchange,
            string routingKey,
            IReadOnlyBasicProperties properties,
            ReadOnlyMemory<byte> body,
            CancellationToken cancellationToken = default)
        {
            // The client reuses the memory of the body.
            var delivery = new Delivery(deliveryTag, properties, body.ToArray());
            var handling = _owner.HandleAsync(this, delivery, _interrupting.Token);
            _handling[deliveryTag] = handling;
            try
            {
                await handling;
            }
            finally
            {
                _handling.TryRemove(deliveryTag, out _);
            }
        }

        /// <summary>Makes the service begin another session.</summary>
        public Task EndAsync()
        {
            _ended.TrySetResult();

            return Task.CompletedTask;
        }

        /// <summary>Interrupts the handlers and waits for them to return their messages.</summary>
        public async Task DrainAsync(TimeSpan limit)
        {
            await _interrupting.CancelAsync();
            await Task.WhenAll(_handling.Values)
                .WaitAsync(limit)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        public Task AcknowledgeAsync(ulong tag) =>
            SettleAsync(token => Channel.BasicAckAsync(tag, multiple: false, token));

        public Task ReturnAsync(ulong tag) =>
            SettleAsync(token => Channel.BasicNackAsync(tag, multiple: false, requeue: true, token));

        /// <summary>
        /// Called when the channel closes and when the broker cancels the consumer, as it does if the
        /// queue is deleted.
        /// </summary>
        protected override async Task OnCancelAsync(
            string[] consumerTags,
            CancellationToken cancellationToken = default)
        {
            await base.OnCancelAsync(consumerTags, cancellationToken);
            await EndAsync();
        }

        private async Task SettleAsync(Func<CancellationToken, ValueTask> settle)
        {
            try
            {
                using var timeout = new CancellationTokenSource(_owner.Policy.PublishTimeout);
                await settle(timeout.Token);
            }
            catch (Exception exception)
            {
                // The broker delivers the message again once the channel closes, so the session must end.
                var level = Channel.IsOpen ? LogLevel.Warning : LogLevel.Debug;
                _owner.Logger.Log(level, exception, "A message could not be settled and will be delivered again.");
                await EndAsync();
            }
        }
    }
}
