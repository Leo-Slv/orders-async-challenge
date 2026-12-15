namespace OrderFlow.Core.Modules.Orders.Domain;

/// <summary>
/// Declared in the only order an order can follow. The names are part of the HTTP contract and of the
/// database.
/// </summary>
public enum OrderStatus
{
    Pending,
    Processing,
    Completed,
}
