namespace OrderFlow.Core.Modules.Orders.Domain;

/// <summary>A status the order reached, and when.</summary>
public sealed record OrderStatusChange(OrderStatus Status, DateTimeOffset OccurredAt);
