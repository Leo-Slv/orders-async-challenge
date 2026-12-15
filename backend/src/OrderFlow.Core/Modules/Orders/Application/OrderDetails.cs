using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

/// <param name="Summary">The same data shown in the list.</param>
/// <param name="History">Every status the order reached, from first to last.</param>
public sealed record OrderDetails(OrderSummary Summary, IReadOnlyList<OrderStatusChange> History);
