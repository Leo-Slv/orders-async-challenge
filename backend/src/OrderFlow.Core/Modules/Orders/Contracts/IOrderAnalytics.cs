namespace OrderFlow.Core.Modules.Orders.Contracts;

/// <summary>Totals about the orders, for other modules. Nothing here identifies an order or a customer.</summary>
public interface IOrderAnalytics
{
    /// <summary>Counts the orders created in the range.</summary>
    Task<int> CountCreatedAsync(InstantRange range, CancellationToken cancellationToken);

    /// <summary>Counts the orders by the status they have now.</summary>
    Task<OrderCounts> CountByStatusAsync(CancellationToken cancellationToken);

    /// <summary>Measures the orders completed in the range, from Pending to Completed.</summary>
    Task<ApprovalTime> GetApprovalTimeAsync(InstantRange range, CancellationToken cancellationToken);

    /// <summary>Adds up the orders completed in the range.</summary>
    Task<CompletedTotal> GetCompletedTotalAsync(InstantRange range, CancellationToken cancellationToken);
}

/// <summary>Includes the start and excludes the end, both in UTC. A missing limit leaves that side open.</summary>
public sealed record InstantRange(DateTimeOffset? Start, DateTimeOffset? End);

public sealed record OrderCounts(int Pending, int Processing, int Completed);

/// <param name="Count">How many orders were measured.</param>
/// <param name="Average">Null when there was none.</param>
public sealed record ApprovalTime(int Count, TimeSpan? Average);

public sealed record CompletedTotal(int Count, decimal Total);
