using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class ReadOrdersTests(PostgresServer postgres)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_is_empty_without_orders()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        (await api.Client.GetStringAsync("/orders", Cancellation)).Should().Be("[]");
    }

    [Fact]
    public async Task List_has_every_order_from_newest_to_oldest_then_by_id()
    {
        var clock = new FixedClock(Start);
        await using var api = await OrdersApi.StartAsync(
            postgres, services => services.AddSingleton<TimeProvider>(clock));
        var sameInstant = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            sameInstant.Add(await api.CreateOrderAsync());
        }

        clock.Now = Start.AddDays(1);
        var newest = await api.CreateOrderAsync();
        clock.Now = Start.AddDays(-1);
        var oldest = await api.CreateOrderAsync();

        // The id is the first field of the JSON, and its text sorts like the value.
        var expected = sameInstant.OrderDescending(StringComparer.Ordinal).Prepend(newest).Append(oldest);
        (await api.Client.GetStringAsync("/orders", Cancellation)).Should().Be($"[{string.Join(',', expected)}]");
    }

    [Fact]
    public async Task Details_show_the_history_in_order()
    {
        await using var api = await OrdersApi.StartAsync(
            postgres, services => services.AddSingleton<TimeProvider>(new FixedClock(Start)));
        using var created = JsonDocument.Parse(await api.CreateOrderAsync());
        var id = created.RootElement.GetProperty("id").GetGuid();

        // The first two have the same instant, so it alone does not define the order.
        await api.ProcessOrderAsync(id, startedAt: Start, completedAt: Start.AddSeconds(5));

        using var order = JsonDocument.Parse(await api.Client.GetStringAsync($"/orders/{id}", Cancellation));
        order.RootElement.GetProperty("status").GetString().Should().Be("Completed");
        order.RootElement.GetProperty("version").GetInt32().Should().Be(3);
        order.RootElement.GetProperty("createdAt").GetString().Should().Be("2026-12-15T13:45:30Z");
        order.RootElement.GetProperty("history").GetRawText().Should().Be(
            """[{"status":"Pending","occurredAt":"2026-12-15T13:45:30Z"},"""
            + """{"status":"Processing","occurredAt":"2026-12-15T13:45:30Z"},"""
            + """{"status":"Completed","occurredAt":"2026-12-15T13:45:35Z"}]""");
    }
}
