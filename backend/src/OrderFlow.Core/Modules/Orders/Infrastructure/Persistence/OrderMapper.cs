using OrderFlow.Core.Modules.Orders.Domain;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

internal static class OrderMapper
{
    public static OrderPersistenceModel ToModel(Order order) => new()
    {
        Id = order.Id,
        Customer = order.Customer,
        Product = order.Product,
        Amount = order.Amount,
        Status = order.Status,
        CreatedAt = order.CreatedAt,
        Version = order.Version,
        History = [.. order.History.Select(change => ToModel(order.Id, change))],
    };

    public static Order ToDomain(OrderPersistenceModel model) => Order.Rehydrate(
        model.Id,
        model.Customer,
        model.Product,
        model.Amount,
        model.Version,
        InSequence(model.History.Select(change => new OrderStatusChange(change.Status, change.OccurredAt))));

    /// <summary>
    /// Copies what can change to the tracked model. EF Core keeps the version it loaded and only updates
    /// the row that still has it.
    /// </summary>
    public static void ApplyChanges(Order order, OrderPersistenceModel model)
    {
        model.Status = order.Status;
        model.Version = order.Version;
        model.History.AddRange(order.History
            .Where(change => model.History.TrueForAll(stored => stored.Status != change.Status))
            .Select(change => ToModel(order.Id, change))
            .ToList());
    }

    /// <summary>
    /// Sorts by status, not by instant: each status appears once, always in the same sequence, and two
    /// changes may have the same instant.
    /// </summary>
    public static IReadOnlyList<OrderStatusChange> InSequence(IEnumerable<OrderStatusChange> history) =>
        [.. history.OrderBy(change => change.Status)];

    private static OrderStatusHistoryPersistenceModel ToModel(Guid orderId, OrderStatusChange change) => new()
    {
        OrderId = orderId,
        Status = change.Status,
        OccurredAt = change.OccurredAt,
    };
}
