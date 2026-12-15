namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Handles the messages of a consumer. The same message can be delivered more than once, even at the
/// same time, so handlers must be idempotent.
/// </summary>
public interface IMessageHandler
{
    /// <summary>
    /// Returns only after the effects are saved, because the message is then acknowledged. A
    /// <see cref="PermanentMessageException"/> sends it to the failed queue, and any other exception
    /// schedules a retry. Cancellation returns it to the queue without counting as a failure.
    /// </summary>
    Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken);
}
