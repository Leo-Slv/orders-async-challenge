using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Orders.Contracts;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Assistant;

public sealed class OrderAnalyticsTests(PostgresServer postgres)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Instant = TimeSpan.FromMicroseconds(1);
    private static readonly InstantRange Month = new(Start, End);
    private static readonly InstantRange Always = new(null, null);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_orders_the_totals_are_zero_and_there_is_no_average()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        (await ReadAsync(api, orders => orders.CountCreatedAsync(Always, Cancellation))).Should().Be(0);
        (await ReadAsync(api, orders => orders.CountByStatusAsync(Cancellation))).Should().Be(new OrderCounts(0, 0, 0));
        (await ReadAsync(api, orders => orders.GetApprovalTimeAsync(Always, Cancellation)))
            .Should().Be(new ApprovalTime(0, null));
        (await ReadAsync(api, orders => orders.GetCompletedTotalAsync(Always, Cancellation)))
            .Should().Be(new CompletedTotal(0, 0));
    }

    [Fact]
    public async Task Created_orders_include_the_start_of_the_range_and_exclude_its_end()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        foreach (var createdAt in new[] { Start - Instant, Start, End - Instant, End })
        {
            await AddAsync(api, 1m, createdAt);
        }

        (await ReadAsync(api, orders => orders.CountCreatedAsync(Month, Cancellation))).Should().Be(2);
        (await ReadAsync(api, orders => orders.CountCreatedAsync(Always, Cancellation))).Should().Be(4);
    }

    [Fact]
    public async Task Orders_are_counted_by_their_current_status()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddAsync(api, 1m, Start);
        await AddAsync(api, 1m, Start);
        await AddAsync(api, 1m, Start);
        await AddAsync(api, 1m, Start, processingAt: Start.AddSeconds(1));
        await AddAsync(api, 1m, Start, Start.AddSeconds(1), Start.AddSeconds(6));
        await AddAsync(api, 1m, Start, Start.AddSeconds(1), Start.AddSeconds(6));

        (await ReadAsync(api, orders => orders.CountByStatusAsync(Cancellation))).Should().Be(new OrderCounts(3, 1, 2));
    }

    [Fact]
    public async Task Completed_orders_count_by_when_they_were_completed_and_not_created()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        // Created before the month and completed at its first instant.
        await AddCompletedAsync(api, 100.10m, Start, TimeSpan.FromSeconds(6));
        await AddCompletedAsync(api, 0.05m, End - Instant, TimeSpan.FromSeconds(9));
        // Completed outside the month, the second one after being created in it.
        await AddCompletedAsync(api, 1000m, Start - Instant, TimeSpan.FromDays(2));
        await AddCompletedAsync(api, 2000m, End, TimeSpan.FromDays(3));
        // Not completed.
        await AddAsync(api, 5000m, Start);
        await AddAsync(api, 5000m, Start, processingAt: Start.AddSeconds(1));

        (await ReadAsync(api, orders => orders.GetCompletedTotalAsync(Month, Cancellation)))
            .Should().Be(new CompletedTotal(2, 100.15m));
        (await ReadAsync(api, orders => orders.GetApprovalTimeAsync(Month, Cancellation)))
            .Should().Be(new ApprovalTime(2, TimeSpan.FromSeconds(7.5)));
        (await ReadAsync(api, orders => orders.GetCompletedTotalAsync(Always, Cancellation)))
            .Should().Be(new CompletedTotal(4, 3100.15m));
        (await ReadAsync(api, orders => orders.GetApprovalTimeAsync(Always, Cancellation)))
            .Should().Be(new ApprovalTime(4, (TimeSpan.FromDays(5) + TimeSpan.FromSeconds(15)) / 4));
    }

    private static async Task<T> ReadAsync<T>(OrdersApi api, Func<IOrderAnalytics, Task<T>> read)
    {
        await using var scope = api.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<IOrderAnalytics>());
    }

    private static Task AddCompletedAsync(OrdersApi api, decimal amount, DateTimeOffset completedAt, TimeSpan took) =>
        AddAsync(api, amount, completedAt - took, completedAt - (took / 2), completedAt);

    /// <summary>Writes the rows directly, so that the expected totals do not depend on the code that is tested.</summary>
    private static async Task AddAsync(
        OrdersApi api,
        decimal amount,
        DateTimeOffset createdAt,
        DateTimeOffset? processingAt = null,
        DateTimeOffset? completedAt = null)
    {
        var id = Guid.NewGuid();
        (string Status, DateTimeOffset? At)[] steps =
            [("Pending", createdAt), ("Processing", processingAt), ("Completed", completedAt)];
        var history = steps.Where(step => step.At is not null).ToList();

        await ExecuteAsync(
            api,
            """
            INSERT INTO orders.orders (id, customer, product, amount, status, created_at, version)
            VALUES ($1, 'Maria', 'Teclado', $2, $3, $4, $5)
            """,
            id, amount, history[^1].Status, createdAt, history.Count);
        foreach (var (status, at) in history)
        {
            await ExecuteAsync(
                api,
                "INSERT INTO orders.order_status_history (order_id, status, occurred_at) VALUES ($1, $2, $3)",
                id, status, at!.Value);
        }
    }

    private static async Task ExecuteAsync(OrdersApi api, string sql, params object[] values)
    {
        await using var command = api.Database.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new() { Value = value });
        }

        await command.ExecuteNonQueryAsync(Cancellation);
    }
}
