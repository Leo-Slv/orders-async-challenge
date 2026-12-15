namespace OrderFlow.Core.Modules.Orders.Application;

/// <summary>
/// Another process changed the same data first, and nothing was saved here. The caller must read the
/// order again, in a new scope, before deciding what to do.
/// </summary>
public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("The data was changed by another process.", innerException);
