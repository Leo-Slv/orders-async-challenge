namespace OrderFlow.Core.Modules.Orders.Application;

/// <summary>Input not yet validated. A null field is absent or could not be read.</summary>
public sealed record CreateOrderCommand(string? Customer, string? Product, decimal? Amount);
