namespace OrderFlow.Core.Modules.Orders.Application;

public abstract record CreateOrderResult
{
    private CreateOrderResult()
    {
    }

    public sealed record Created(OrderSummary Order) : CreateOrderResult;

    /// <param name="Errors">The messages of each invalid field, by its name in the HTTP contract.</param>
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : CreateOrderResult;
}
