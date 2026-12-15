using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application.Abstractions;

/// <summary>Registers changes without saving them: <see cref="IUnitOfWork"/> does that.</summary>
public interface IOrderRepository
{
    void Add(Order order);

    Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Registers the changes made to an order that this repository returned.</summary>
    void Update(Order order);
}
