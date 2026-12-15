using System.Text.Json;

namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>An event stored for publication, mapped by the DbContext of the module that raised it.</summary>
public sealed class OutboxMessage
{
    // EF Core also uses this constructor, matching parameters to properties by name.
    private OutboxMessage(Guid id, Guid correlationId, string eventType, string payload, DateTimeOffset occurredAt)
    {
        Id = id;
        CorrelationId = correlationId;
        EventType = eventType;
        Payload = payload;
        OccurredAt = occurredAt;
    }

    /// <summary>The event's MessageId.</summary>
    public Guid Id { get; private init; }

    public Guid CorrelationId { get; private init; }

    public string EventType { get; private init; }

    /// <summary>The event's payload as JSON, with camelCase names.</summary>
    public string Payload { get; private init; }

    /// <summary>Always in UTC, the only offset Npgsql accepts for timestamptz.</summary>
    public DateTimeOffset OccurredAt { get; private init; }

    public static OutboxMessage From(IntegrationEvent integrationEvent) => new(
        integrationEvent.MessageId,
        integrationEvent.CorrelationId,
        integrationEvent.EventType,
        JsonSerializer.Serialize(integrationEvent.Payload, JsonSerializerOptions.Web),
        integrationEvent.OccurredAt.ToUniversalTime());
}
