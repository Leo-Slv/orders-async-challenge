using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

internal sealed class OrderQueries(OrdersDbContext context) : IOrderQueries
{
    public async Task<IReadOnlyList<OrderSummary>> ListAsync(CancellationToken cancellationToken) =>
        await context.Orders
            .AsNoTracking()
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Id)
            .Select(order => new OrderSummary(
                order.Id,
                order.Customer,
                order.Product,
                order.Amount,
                order.Status,
                order.CreatedAt,
                order.Version))
            .ToListAsync(cancellationToken);

    public async Task<OrderDetails?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var details = await context.Orders
            .AsNoTracking()
            .Where(order => order.Id == id)
            .Select(order => new OrderDetails(
                new OrderSummary(
                    order.Id,
                    order.Customer,
                    order.Product,
                    order.Amount,
                    order.Status,
                    order.CreatedAt,
                    order.Version),
                order.History
                    .Select(change => new OrderStatusChange(change.Status, change.OccurredAt))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        return details is null ? null : details with { History = OrderMapper.InSequence(details.History) };
    }
}
