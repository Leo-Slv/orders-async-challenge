using System.Diagnostics;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

/// <summary>Shares the DbContext of the orders, so that both are saved in the same transaction.</summary>
internal sealed class OrdersOutbox(OrdersDbContext context) : IOutbox
{
    public void Enqueue(IntegrationEvent integrationEvent) =>
        context.OutboxMessages.Add(OutboxMessage.From(integrationEvent, GetTraceParent()));

    // An HTTP client chooses the header its trace starts from. An invalid one may lead to an id of another
    // format and of any length, which would not fit in the column.
    private static string? GetTraceParent() =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null;
}
