using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

internal sealed class OrderStatusHistoryPersistenceModel
{
    public required Guid OrderId { get; init; }

    public required OrderStatus Status { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
