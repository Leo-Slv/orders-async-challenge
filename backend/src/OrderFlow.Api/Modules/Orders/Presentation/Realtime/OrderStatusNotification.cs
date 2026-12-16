namespace OrderFlow.Api.Modules.Orders.Presentation.Realtime;

/// <summary>Tells the browser which order to read again. The HTTP API remains the source of the data.</summary>
/// <param name="OrderId">The order that changed.</param>
/// <param name="Version">Lets the browser ignore a change that it already shows.</param>
internal sealed record OrderStatusNotification(Guid OrderId, int Version);
