using System.Text.Json;

namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>A message delivered by the broker, with the metadata of its <see cref="IntegrationEvent"/>.</summary>
/// <param name="MessageId">The same in every delivery of the message, including retries.</param>
/// <param name="CorrelationId">Groups the messages that belong to the same business operation.</param>
/// <param name="EventType">The stable name of the event.</param>
/// <param name="OccurredAt">When the event happened, not when it was delivered.</param>
/// <param name="Payload">The event's own content, not validated yet.</param>
public sealed record ReceivedMessage(
    Guid MessageId,
    Guid CorrelationId,
    string EventType,
    DateTimeOffset OccurredAt,
    JsonElement Payload);
