using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;

/// <summary>An order left its previous status. Its creation is announced by <see cref="OrderCreated"/>.</summary>
/// <param name="Status">The name of the new status, as in the HTTP API.</param>
/// <param name="Version">The version of the order after the change, which tells old events from new ones.</param>
public sealed record OrderStatusChanged(
    Guid MessageId,
    Guid OrderId,
    string Status,
    int Version,
    DateTimeOffset OccurredAt)
    : IntegrationEvent(MessageId, CorrelationId: OrderId, EventName, OccurredAt)
{
    public const string EventName = "OrderStatusChanged";

    public override object Payload => new { OrderId, Status, Version };
}
