using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

internal sealed class OrderRepository(OrdersDbContext context) : IOrderRepository
{
    public void Add(Order order) => context.Orders.Add(OrderMapper.ToModel(order));

    public async Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var model = await context.Orders
            .Include(order => order.History)
            .SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

        return model is null ? null : OrderMapper.ToDomain(model);
    }

    public void Update(Order order)
    {
        var tracked = context.Orders.Local.FindEntry(order.Id)
            ?? throw new InvalidOperationException("The order was not loaded by this repository.");

        OrderMapper.ApplyChanges(order, tracked.Entity);
    }
}
