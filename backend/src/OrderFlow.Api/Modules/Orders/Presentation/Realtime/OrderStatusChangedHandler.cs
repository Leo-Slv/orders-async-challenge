using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Api.Modules.Orders.Presentation.Realtime;

/// <summary>Notifies every connected browser. Repeating a notification has no effect on them.</summary>
internal sealed class OrderStatusChangedHandler(IHubContext<OrdersHub> hub) : IMessageHandler
{
    /// <summary>The name that the browsers listen to.</summary>
    private const string ClientMethod = "OrderStatusChanged";

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        RespectRequiredConstructorParameters = true,
    };

    public Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync(ClientMethod, ReadNotification(message), cancellationToken);

    private static OrderStatusNotification ReadNotification(ReceivedMessage message)
    {
        try
        {
            return message.Payload.Deserialize<OrderStatusNotification>(Strict) ?? throw Invalid();
        }
        catch (JsonException exception)
        {
            throw Invalid(exception);
        }
    }

    private static PermanentMessageException Invalid(JsonException? exception = null) =>
        new("invalid_payload", "The payload has no valid orderId and version.", exception);
}
