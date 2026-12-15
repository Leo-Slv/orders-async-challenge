using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

internal sealed class OrdersUnitOfWork(OrdersDbContext context) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            // EF Core runs each SaveChanges in one transaction.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            throw new ConcurrencyConflictException(exception);
        }
    }

    // A repeated status or message may be refused before the version is compared.
    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: OrderStatusHistoryConfiguration.PrimaryKey or InboxMessageConfiguration.PrimaryKey,
        };
}
