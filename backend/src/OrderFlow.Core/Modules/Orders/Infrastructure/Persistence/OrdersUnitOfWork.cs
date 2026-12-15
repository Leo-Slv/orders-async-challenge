using OrderFlow.Core.Modules.Orders.Application.Abstractions;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

internal sealed class OrdersUnitOfWork(OrdersDbContext context) : IUnitOfWork
{
    // EF Core runs each SaveChanges in one transaction.
    public Task SaveChangesAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
