using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

internal sealed class OrderPersistenceModel
{
    public required Guid Id { get; init; }

    public required string Customer { get; init; }

    public required string Product { get; init; }

    public required decimal Amount { get; init; }

    public required OrderStatus Status { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required int Version { get; set; }

    public List<OrderStatusHistoryPersistenceModel> History { get; init; } = [];
}
