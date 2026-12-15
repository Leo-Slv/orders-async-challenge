using System.Text.Json;
using OrderFlow.Core.Modules.Messaging.Contracts;
using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>Converts messages to and from the JSON that travels through the broker.</summary>
internal static class MessageEnvelope
{
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static byte[] Write(OutboxMessage message)
    {
        using var payload = JsonDocument.Parse(message.Payload);

        return JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                MessageId = message.Id,
                message.CorrelationId,
                message.EventType,
                // Unlike DateTimeOffset, a UTC DateTime is written with Z.
                OccurredAt = message.OccurredAt.UtcDateTime,
                Payload = payload.RootElement,
            },
            JsonSerializerOptions.Web);
    }

    /// <summary>The ids repeat the body only to be visible in the broker's panel.</summary>
    public static BasicProperties CreateProperties(OutboxMessage message) => new()
    {
        MessageId = message.Id.ToString(),
        CorrelationId = message.CorrelationId.ToString(),
        Type = message.EventType,
        ContentType = "application/json",
        Persistent = true,
    };

    /// <exception cref="PermanentMessageException">The body does not have the expected format.</exception>
    public static ReceivedMessage Read(ReadOnlySpan<byte> body)
    {
        ReceivedMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<ReceivedMessage>(body, Strict);
        }
        catch (JsonException exception)
        {
            throw Unreadable(exception);
        }

        return message is not null && message.MessageId != Guid.Empty ? message : throw Unreadable();
    }

    private static PermanentMessageException Unreadable(JsonException? exception = null) =>
        new("unreadable_message", "The body of the message does not have the expected format.", exception);
}
