using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Api.Modules.Orders.Presentation;

/// <param name="CreatedAt">A UTC DateTime, which is serialized with Z; DateTimeOffset would use +00:00.</param>
public sealed record OrderResponse(
    Guid Id,
    string Customer,
    string Product,
    decimal Amount,
    OrderStatus Status,
    DateTime CreatedAt,
    int Version);
