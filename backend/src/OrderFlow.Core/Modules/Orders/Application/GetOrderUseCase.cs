using OrderFlow.Core.Modules.Orders.Application.Abstractions;

namespace OrderFlow.Core.Modules.Orders.Application;

public sealed class GetOrderUseCase(IOrderQueries queries)
{
    /// <summary>Returns null when the order does not exist.</summary>
    public Task<OrderDetails?> ExecuteAsync(Guid id, CancellationToken cancellationToken) =>
        queries.FindAsync(id, cancellationToken);
}
