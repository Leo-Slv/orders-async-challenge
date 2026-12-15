using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;

/// <summary>An order was created and waits for processing. Consumers read its data from the database.</summary>
public sealed record OrderCreated(Guid MessageId, Guid OrderId, DateTimeOffset OccurredAt)
    : IntegrationEvent(MessageId, CorrelationId: OrderId, EventName, OccurredAt)
{
    public const string EventName = "OrderCreated";

    public override object Payload => new { OrderId };
}
