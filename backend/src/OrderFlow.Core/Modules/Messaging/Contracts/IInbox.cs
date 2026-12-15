namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Remembers the messages each consumer completed. The module that owns the business data implements
/// it over its own DbContext, so that the completion and its effects are saved in the same transaction.
/// </summary>
public interface IInbox
{
    /// <summary>
    /// Tells whether the consumer already completed the message. False does not rule out another
    /// delivery in progress: the unique key decides when saving.
    /// </summary>
    Task<bool> IsCompletedAsync(string consumer, Guid messageId, CancellationToken cancellationToken);

    /// <summary>Registers the completion without saving it: the caller's unit of work does that.</summary>
    void Complete(string consumer, Guid messageId, DateTimeOffset processedAt);
}
