using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Api.Modules.Orders.Presentation;

public sealed record OrderDetailsResponse(
    Guid Id,
    string Customer,
    string Product,
    decimal Amount,
    OrderStatus Status,
    DateTime CreatedAt,
    int Version,
    IReadOnlyList<OrderStatusChangeResponse> History);

public sealed record OrderStatusChangeResponse(OrderStatus Status, DateTime OccurredAt);
