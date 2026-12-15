using OrderFlow.Core.Modules.Orders.Application.Abstractions;

namespace OrderFlow.Core.Modules.Orders.Application;

public sealed class ListOrdersUseCase(IOrderQueries queries)
{
    /// <summary>Returns every order, from newest to oldest.</summary>
    public Task<IReadOnlyList<OrderSummary>> ExecuteAsync(CancellationToken cancellationToken) =>
        queries.ListAsync(cancellationToken);
}
