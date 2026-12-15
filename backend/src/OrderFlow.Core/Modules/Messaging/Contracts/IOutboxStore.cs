namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Gives the relay access to the stored messages. The module that owns the outbox table implements it.
/// </summary>
/// <remarks>
/// Safe with several relay instances: a message has at most one valid claim at a time. Each call
/// commits before returning, so no transaction stays open while the relay talks to the broker.
/// Every instant comes from the PostgreSQL clock, the only one all instances share.
/// </remarks>
public interface IOutboxStore
{
    /// <summary>
    /// Claims, under a new claim id, the oldest pending messages that are neither leased nor paused,
    /// and counts one more attempt for each. Messages being claimed by another instance are skipped,
    /// not waited for.
    /// </summary>
    /// <param name="batchSize">The maximum number of messages to claim.</param>
    /// <param name="lease">How long the claim is valid. After that, another instance may take over.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The claim, with no messages when there is nothing to publish.</returns>
    Task<OutboxClaim> ClaimAsync(int batchSize, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the message as published and ends its claim. Call it only after the broker's confirmation.
    /// An expired lease is still accepted if no other instance has claimed the message.
    /// </summary>
    /// <returns>False, with no effect, when the message no longer belongs to the claim.</returns>
    Task<bool> MarkPublishedAsync(Guid messageId, Guid claimId, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the claim of a message that was not published. It can be claimed again after the pause.
    /// </summary>
    /// <returns>False, with no effect, when the message no longer belongs to the claim.</returns>
    Task<bool> ReleaseAsync(Guid messageId, Guid claimId, TimeSpan pause, CancellationToken cancellationToken);
}
