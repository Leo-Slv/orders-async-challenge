namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Records that a consumer completed a message. A message still being processed has no record.
/// Mapped by the DbContext of the module that owns the effects.
/// </summary>
// EF Core also uses this constructor, matching parameters to properties by name.
public sealed class InboxMessage(string consumer, Guid messageId, DateTimeOffset processedAt)
{
    /// <summary>The consumer's stable name. Unique together with <see cref="MessageId"/>.</summary>
    public string Consumer { get; private init; } = consumer;

    public Guid MessageId { get; private init; } = messageId;

    /// <summary>Always in UTC, the only offset Npgsql accepts for timestamptz.</summary>
    public DateTimeOffset ProcessedAt { get; private init; } = processedAt.ToUniversalTime();
}
