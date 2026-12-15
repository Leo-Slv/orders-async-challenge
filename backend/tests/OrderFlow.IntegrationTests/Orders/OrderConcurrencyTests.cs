using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class OrderConcurrencyTests(PostgresServer postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_first_of_two_changes_to_the_same_version_is_stored()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var id = await CreateAsync(api);
        // Each scope has its own DbContext, as two workers would.
        await using var first = api.CreateScope();
        await using var second = api.CreateScope();
        var firstOrder = await LoadAsync(first, id);
        var secondOrder = await LoadAsync(second, id);

        firstOrder.StartProcessing(firstOrder.CreatedAt.AddSeconds(1));
        secondOrder.StartProcessing(secondOrder.CreatedAt.AddSeconds(2));
        await SaveAsync(first, firstOrder);
        var saveSecond = () => SaveAsync(second, secondOrder);

        await saveSecond.Should().ThrowAsync<ConcurrencyConflictException>();
        await using var check = api.CreateScope();
        var stored = await LoadAsync(check, id);
        stored.Version.Should().Be(2);
        stored.Status.Should().Be(OrderStatus.Processing);
        stored.History.Should().Equal(firstOrder.History);
    }

    [Fact]
    public async Task The_version_alone_detects_the_conflict()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var id = await CreateAsync(api);
        await using var scope = api.CreateScope();
        var order = await LoadAsync(scope, id);
        order.StartProcessing(order.CreatedAt);

        // Here no repeated status would stop the change: only the version differs.
        await api.ExecuteAsync("UPDATE orders.orders SET version = 2");
        var save = () => SaveAsync(scope, order);

        (await save.Should().ThrowAsync<ConcurrencyConflictException>())
            .WithInnerException<DbUpdateConcurrencyException>();
        (await api.CountRowsAsync()).Should().Be((1, 1, 1));
        await using var check = api.CreateScope();
        (await LoadAsync(check, id)).Status.Should().Be(OrderStatus.Pending);
    }

    [Fact]
    public async Task Database_refuses_a_repeated_status_in_the_history()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var id = await CreateAsync(api);

        var insert = (string status) => api.ExecuteAsync(
            $"INSERT INTO orders.order_status_history VALUES ('{id}', '{status}', now())");
        var repeat = () => insert("Pending");

        (await repeat.Should().ThrowAsync<PostgresException>())
            .Which.ConstraintName.Should().Be("pk_order_status_history");
        await insert("Processing");
    }

    [Fact]
    public async Task Repeated_order_id_is_not_taken_for_a_conflict()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var id = await CreateAsync(api);
        await using var scope = api.CreateScope();
        scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .Add(Order.Create(id, "a", "b", 1m, DateTimeOffset.UnixEpoch));
        var save = () => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Cancellation);

        (await save.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.ConstraintName.Should().Be("pk_orders");
    }

    private static async Task<Guid> CreateAsync(OrdersApi api)
    {
        using var order = JsonDocument.Parse(await api.CreateOrderAsync());
        return order.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Order> LoadAsync(AsyncServiceScope scope, Guid id) =>
        (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().FindAsync(id, Cancellation))!;

    private static Task SaveAsync(AsyncServiceScope scope, Order order)
    {
        scope.ServiceProvider.GetRequiredService<IOrderRepository>().Update(order);
        return scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Cancellation);
    }
}
