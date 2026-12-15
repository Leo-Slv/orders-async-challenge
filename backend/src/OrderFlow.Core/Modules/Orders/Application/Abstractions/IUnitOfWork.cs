namespace OrderFlow.Core.Modules.Orders.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>Saves everything registered so far, orders, outbox and inbox, in a single transaction.</summary>
    /// <exception cref="ConcurrencyConflictException">Another process changed the same data first.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
