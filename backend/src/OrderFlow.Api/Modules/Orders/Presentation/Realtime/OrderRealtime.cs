using Microsoft.AspNetCore.Http.Connections;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;

namespace OrderFlow.Api.Modules.Orders.Presentation.Realtime;

/// <summary>From the status events in the broker to the browsers connected to the hub.</summary>
internal static class OrderRealtime
{
    /// <summary>Also where the origin of the requests is checked.</summary>
    internal const string Path = "/hubs/orders";

    // The browser gives the connection up after 15 seconds of silence.
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(5);

    /// <summary>Requires the messaging module.</summary>
    public static IServiceCollection AddOrderRealtime(this IServiceCollection services)
    {
        services.AddSignalR().AddHubOptions<OrdersHub>(options => options.KeepAliveInterval = KeepAlive);

        return services
            .AddNotificationConsumer()
            .AddMessageHandler<OrderStatusChangedHandler>(OrderStatusChanged.EventName);
    }

    /// <summary>
    /// Only WebSocket: where it is blocked, the browser reads the orders periodically. A connection lasts as
    /// long as its access token, and the browser opens another one with a new token.
    /// </summary>
    public static void MapOrderRealtime(this IEndpointRouteBuilder endpoints) => endpoints
        .MapHub<OrdersHub>(Path, options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            options.CloseOnAuthenticationExpiration = true;
        })
        .RequireAuthorization();
}
