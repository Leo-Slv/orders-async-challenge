using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Orders.Contracts;
using OrderFlow.Core.Modules.Orders.Domain;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

/// <summary>Every total is calculated by the database, in a single command.</summary>
internal sealed class OrderAnalytics(OrdersDbContext context) : IOrderAnalytics
{
    public Task<int> CountCreatedAsync(InstantRange range, CancellationToken cancellationToken)
    {
        var orders = context.Orders.AsNoTracking();
        if (range.Start is { } start)
        {
            orders = orders.Where(order => order.CreatedAt >= start);
        }

        if (range.End is { } end)
        {
            orders = orders.Where(order => order.CreatedAt < end);
        }

        return orders.CountAsync(cancellationToken);
    }

    public async Task<OrderCounts> CountByStatusAsync(CancellationToken cancellationToken)
    {
        var counts = await context.Orders
            .AsNoTracking()
            .GroupBy(order => order.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Status, group => group.Count, cancellationToken);

        return new OrderCounts(
            counts.GetValueOrDefault(OrderStatus.Pending),
            counts.GetValueOrDefault(OrderStatus.Processing),
            counts.GetValueOrDefault(OrderStatus.Completed));
    }

    public async Task<ApprovalTime> GetApprovalTimeAsync(InstantRange range, CancellationToken cancellationToken)
    {
        var result = await CompletionsIn(range)
            .Join(
                context.Set<OrderStatusHistoryPersistenceModel>().Where(change => change.Status == OrderStatus.Pending),
                completion => completion.OrderId,
                creation => creation.OrderId,
                (completion, creation) => new { Took = completion.OccurredAt - creation.OccurredAt })
            .GroupBy(_ => 1)
            .Select(group => new { Count = group.Count(), Average = EF.Functions.Average(group.Select(order => order.Took)) })
            .SingleOrDefaultAsync(cancellationToken);

        return new ApprovalTime(result?.Count ?? 0, result?.Average);
    }

    public async Task<CompletedTotal> GetCompletedTotalAsync(InstantRange range, CancellationToken cancellationToken)
    {
        var result = await CompletionsIn(range)
            .Join(context.Orders, completion => completion.OrderId, order => order.Id, (_, order) => order.Amount)
            .GroupBy(_ => 1)
            .Select(group => new { Count = group.Count(), Total = group.Sum() })
            .SingleOrDefaultAsync(cancellationToken);

        return new CompletedTotal(result?.Count ?? 0, result?.Total ?? 0);
    }

    private IQueryable<OrderStatusHistoryPersistenceModel> CompletionsIn(InstantRange range)
    {
        var completions = context.Set<OrderStatusHistoryPersistenceModel>()
            .AsNoTracking()
            .Where(change => change.Status == OrderStatus.Completed);
        if (range.Start is { } start)
        {
            completions = completions.Where(change => change.OccurredAt >= start);
        }

        return range.End is { } end ? completions.Where(change => change.OccurredAt < end) : completions;
    }
}
