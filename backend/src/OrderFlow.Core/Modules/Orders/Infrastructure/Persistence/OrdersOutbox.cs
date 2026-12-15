using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

/// <summary>Shares the DbContext of the orders, so that both are saved in the same transaction.</summary>
internal sealed class OrdersOutbox(OrdersDbContext context) : IOutbox
{
    public void Enqueue(IntegrationEvent integrationEvent) =>
        context.OutboxMessages.Add(OutboxMessage.From(integrationEvent));
}
