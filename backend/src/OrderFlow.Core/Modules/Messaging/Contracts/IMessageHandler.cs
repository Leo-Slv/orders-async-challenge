namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Handles the messages of a consumer. The same message can be delivered more than once, even at the
/// same time, so handlers must be idempotent.
/// </summary>
public interface IMessageHandler
{
    /// <summary>
    /// Returns only after the effects are saved, because the message is then acknowledged. Cancellation
    /// returns it to the queue without counting as a failure. In the order processing queue, a
    /// <see cref="PermanentMessageException"/> sends the message to the failed queue, and any other
    /// exception schedules a retry. A notification that fails is discarded.
    /// </summary>
    Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken);
}
