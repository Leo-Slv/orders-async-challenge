namespace OrderFlow.Core.Modules.Assistant.Application;

/// <summary>What a query found, exactly as calculated by the database.</summary>
public abstract record QueryResult
{
    private QueryResult()
    {
    }

    public sealed record CreatedOrders(Period Period, int Count) : QueryResult;

    public sealed record OrdersByStatus(int Pending, int Processing, int Completed) : QueryResult;

    /// <param name="Period">When the orders were completed.</param>
    /// <param name="Count">How many orders were measured.</param>
    /// <param name="AverageSeconds">Null when there was none.</param>
    public sealed record ApprovalTime(Period Period, int Count, decimal? AverageSeconds) : QueryResult;

    /// <param name="Period">When the orders were completed.</param>
    public sealed record CompletedTotal(Period Period, int Count, decimal Total) : QueryResult;
}
