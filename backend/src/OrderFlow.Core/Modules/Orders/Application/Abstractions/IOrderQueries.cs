namespace OrderFlow.Core.Modules.Orders.Application.Abstractions;

/// <summary>Reads that skip the aggregate, for display only.</summary>
public interface IOrderQueries
{
    /// <summary>Returns every order, from newest to oldest.</summary>
    Task<IReadOnlyList<OrderSummary>> ListAsync(CancellationToken cancellationToken);

    Task<OrderDetails?> FindAsync(Guid id, CancellationToken cancellationToken);
}
