using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.Core.Modules.Messaging.Contracts;
using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// Delivers the messages of a queue to their handlers and acknowledges each one after it was handled.
/// What happens to a message that fails is up to each consumer.
/// </summary>
internal abstract class QueueConsumer(DeliveryPolicy policy, IServiceProvider services, ILogger logger)
    : BrokerService(logger)
{
    // How long a session waits for the handlers it interrupted to return their messages.
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UnsubscribeLimit = TimeSpan.FromSeconds(2);

    private volatile bool _subscribed;

    /// <summary>Decides what to do with a message that failed. It must settle the message.</summary>
    protected delegate Task FailureHandler(
        Subscription subscription,
        Delivery delivery,
        Exception failure,
        CancellationToken cancellationToken);

    public override bool IsOperational => _subscribed;

    protected DeliveryPolicy Policy { get; } = policy;

    protected ILogger Logger { get; } = logger;

    /// <param name="connection">The open connection.</param>
    /// <param name="concurrency">How many messages are received and handled at the same time.</param>
    /// <param name="cancellationToken">Cancels the opening.</param>
    protected static async Task<IChannel> OpenChannelAsync(
        IConnection connection,
        ushort concurrency,
        CancellationToken cancellationToken)
    {
        var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: false,
                publisherConfirmationTrackingEnabled: false,
                consumerDispatchConcurrency: concurrency),
            cancellationToken);
        try
        {
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: concurrency, global: false, cancellationToken);

            return channel;
        }
        catch
        {
            await channel.CloseQuietlyAsync();
            throw;
        }
    }

    /// <summary>Consumes the queue until the subscription is lost, which is an exception, or the service stops.</summary>
    protected async Task ConsumeAsync(Subscription subscription, string queue, CancellationToken stoppingToken)
    {
        var channel = subscription.Channel;
        var tag = await channel.BasicConsumeAsync(queue, autoAck: false, subscription, stoppingToken);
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

    private async Task HandleAsync(
        Subscription subscription,
        Delivery delivery,
        FailureHandler handleFailure,
        CancellationToken cancellationToken)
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
            // The client started it for this delivery, and does not see a failure that is handled here.
            MessagingTracing.SetFailure(Activity.Current, exception);
            await handleFailure(subscription, delivery, exception, cancellationToken);
            return;
        }

        await subscription.AcknowledgeAsync(delivery.Tag);
    }

    protected sealed record Delivery(ulong Tag, IReadOnlyBasicProperties Properties, byte[] Body);

    /// <summary>One consumer on the broker, with the messages it has not settled yet.</summary>
    protected sealed class Subscription(QueueConsumer owner, IChannel consuming, FailureHandler handleFailure)
        : AsyncDefaultBasicConsumer(consuming)
    {
        private readonly CancellationTokenSource _interrupting = new();
        private readonly ConcurrentDictionary<ulong, Task> _handling = new();
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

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
            var handling = owner.HandleAsync(this, delivery, handleFailure, _interrupting.Token);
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
                using var timeout = new CancellationTokenSource(owner.Policy.PublishTimeout);
                await settle(timeout.Token);
            }
            catch (Exception exception)
            {
                // The broker delivers the message again once the channel closes, so the session must end.
                var level = Channel.IsOpen ? LogLevel.Warning : LogLevel.Debug;
                owner.Logger.Log(level, exception, "A message could not be settled and will be delivered again.");
                await EndAsync();
            }
        }
    }
}
