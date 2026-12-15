namespace OrderFlow.Core.Modules.Orders.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>Saves everything registered so far, orders and outbox, in a single transaction.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
