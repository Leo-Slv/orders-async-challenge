using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;
using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.Outbox;

/// <summary>
/// Publishes the stored messages. A message is marked only after the broker confirms it, so a crash in
/// between publishes it again: consumers must tolerate that.
/// </summary>
internal sealed class OutboxRelay(
    RabbitMqConnection connection,
    RabbitMqTopology topology,
    DeliveryPolicy policy,
    IServiceScopeFactory scopes,
    ILogger<OutboxRelay> logger) : BrokerService(logger)
{
    // Longer than a cycle can take when everything works.
    private static readonly TimeSpan CycleLimit = TimeSpan.FromSeconds(30);

    // How long the shutdown waits to record what happened to the current batch.
    private static readonly TimeSpan ShutdownLimit = TimeSpan.FromSeconds(5);

    /// <summary>When the last cycle ended well, or zero if the current session had none.</summary>
    private long _lastCycle;

    public override bool IsOperational =>
        Interlocked.Read(ref _lastCycle) is not 0 and var last && Stopwatch.GetElapsedTime(last) < CycleLimit;

    protected override async Task RunSessionAsync(CancellationToken stoppingToken)
    {
        // Nothing is claimed before the channel is open, so a broker that is down uses no attempts.
        var current = await connection.GetAsync(stoppingToken);
        var channel = await current.CreatePublishingChannelAsync(stoppingToken);
        try
        {
            await topology.DeclareAsync(channel, stoppingToken);
            while (channel.IsOpen)
            {
                var count = await PublishBatchAsync(channel, stoppingToken);
                if (Interlocked.Exchange(ref _lastCycle, Stopwatch.GetTimestamp()) == 0)
                {
                    LogWorking();
                }

                if (count < policy.OutboxBatchSize)
                {
                    await Task.Delay(policy.OutboxPollInterval, stoppingToken);
                }
            }

            throw new InvalidOperationException($"The channel was closed: {channel.CloseReason?.ReplyText}");
        }
        finally
        {
            Interlocked.Exchange(ref _lastCycle, 0);
            await channel.CloseQuietlyAsync();
        }
    }

    /// <returns>How many messages were claimed.</returns>
    private async Task<int> PublishBatchAsync(IChannel channel, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
        var claim = await store.ClaimAsync(policy.OutboxBatchSize, policy.OutboxLease, stoppingToken);

        using var publishing = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        publishing.CancelAfter(policy.PublishTimeout);
        var publications = claim.Messages
            .Select(message => (Message: message, Failure: PublishAsync(channel, message, publishing.Token)))
            .ToList();

        // The shutdown interrupts the publications, but their result must still be recorded.
        using var recording = new CancellationTokenSource();
        await using var limit = stoppingToken.Register(() => recording.CancelAfter(ShutdownLimit));
        var timedOut = false;
        foreach (var (message, publication) in publications)
        {
            var failure = await publication;
            if (failure is null)
            {
                await MarkPublishedAsync(store, message, claim.ClaimId, recording.Token);
                continue;
            }

            var interrupted = failure is OperationCanceledException && stoppingToken.IsCancellationRequested;
            timedOut |= failure is OperationCanceledException && !interrupted;
            await ReleaseAsync(store, message, claim.ClaimId, interrupted ? null : failure, recording.Token);
        }

        // The channel may still receive late confirmations, or be stuck, so the next batch uses another.
        return timedOut
            ? throw new TimeoutException("The broker did not confirm the messages in time.")
            : claim.Messages.Count;
    }

    /// <returns>Null when the broker confirmed that the message reached a queue.</returns>
    private static async Task<Exception?> PublishAsync(
        IChannel channel,
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        using var activity = MessagingTracing.StartRelay(message);

        // One bad message must not stop the others, so no exception leaves this method.
        try
        {
            var routingKey = RabbitMqTopology.GetRoutingKey(message.EventType)
                ?? throw new InvalidOperationException($"There is no route for {message.EventType}.");
            await channel.BasicPublishAsync(
                RabbitMqTopology.EventsExchange,
                routingKey,
                mandatory: true,
                MessageEnvelope.CreateProperties(message),
                MessageEnvelope.Write(message),
                cancellationToken);

            return null;
        }
        catch (Exception exception)
        {
            MessagingTracing.SetFailure(activity, exception);

            return exception;
        }
    }

    private async Task MarkPublishedAsync(
        IOutboxStore store,
        OutboxMessage message,
        Guid claimId,
        CancellationToken cancellationToken)
    {
        if (!await store.MarkPublishedAsync(message.Id, claimId, cancellationToken))
        {
            logger.LogWarning(
                "Message {MessageId} was published after its claim was lost, so it may be published twice.",
                message.Id);
        }
    }

    /// <param name="failure">Null when the shutdown interrupted the publication, which needs no pause.</param>
    private async Task ReleaseAsync(
        IOutboxStore store,
        OutboxMessage message,
        Guid claimId,
        Exception? failure,
        CancellationToken cancellationToken)
    {
        var pause = TimeSpan.Zero;
        if (failure is not null)
        {
            pause = policy.GetPublishPause(message.PublishAttempts);
            logger.LogWarning(
                failure,
                "Message {MessageId} was not published in attempt {Attempt}. Next attempt in {Pause}.",
                message.Id,
                message.PublishAttempts,
                pause);
        }

        await store.ReleaseAsync(message.Id, claimId, pause, cancellationToken);
    }
}
