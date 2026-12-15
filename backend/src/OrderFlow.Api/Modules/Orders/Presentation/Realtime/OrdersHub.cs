using Microsoft.AspNetCore.SignalR;

namespace OrderFlow.Api.Modules.Orders.Presentation.Realtime;

/// <summary>Where the browsers connect to be notified. It has no methods because it accepts no commands.</summary>
internal sealed class OrdersHub : Hub;
