namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>An event published to other processes. Each module declares its own.</summary>
/// <param name="MessageId">Identifies the message and stays the same when it is published again.</param>
/// <param name="CorrelationId">Groups the messages that belong to the same business operation.</param>
/// <param name="EventType">The stable name consumers use to recognize the event.</param>
/// <param name="OccurredAt">When the event happened, not when it was published.</param>
public abstract record IntegrationEvent(
    Guid MessageId,
    Guid CorrelationId,
    string EventType,
    DateTimeOffset OccurredAt)
{
    /// <summary>The event's own content, serialized as JSON. It does not repeat the metadata above.</summary>
    public abstract object Payload { get; }
}
