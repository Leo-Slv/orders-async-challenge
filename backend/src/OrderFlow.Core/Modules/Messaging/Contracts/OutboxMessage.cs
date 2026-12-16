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

    /// <summary>
    /// The W3C context of the operation that raised the event, so that its trace continues in the publication.
    /// </summary>
    public string? TraceParent { get; private init; }

    /// <summary>When the broker confirmed the message. Null while it waits for publication.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>The claim that currently holds the message, if any.</summary>
    public Guid? ClaimId { get; private set; }

    /// <summary>The message cannot be claimed before this instant: the end of a lease or of a pause.</summary>
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>How many times the message was claimed for publication, including the current claim.</summary>
    public int PublishAttempts { get; private set; }

    public static OutboxMessage From(IntegrationEvent integrationEvent, string? traceParent = null) => new(
        integrationEvent.MessageId,
        integrationEvent.CorrelationId,
        integrationEvent.EventType,
        JsonSerializer.Serialize(integrationEvent.Payload, JsonSerializerOptions.Web),
        integrationEvent.OccurredAt.ToUniversalTime())
    {
        TraceParent = traceParent,
    };
}
