using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>Uses fixed ids and instants, so that the files have the real JSON, with nothing masked.</summary>
public sealed class OrdersGoldenTests(PostgresServer postgres)
{
    private static readonly DateTimeOffset Now =
        new DateTimeOffset(2026, 12, 15, 13, 45, 30, TimeSpan.Zero).AddMicroseconds(123_456);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Order_created()
    {
        await using var api = await StartAsync();

        await Golden.MatchAsync(await api.CreateOrderAsync());
    }

    [Fact]
    public async Task Order_list()
    {
        await using var api = await StartAsync();
        await api.CreateOrderAsync();
        await api.CreateOrderAsync("João Souza");

        await Golden.MatchAsync(await api.Client.GetStringAsync("/orders", Cancellation));
    }

    [Fact]
    public async Task Order_details()
    {
        await using var api = await StartAsync();
        await api.CreateOrderAsync();
        await api.ProcessOrderAsync(SequentialIds.At(1), Now.AddSeconds(1), Now.AddSeconds(6));

        await Golden.MatchAsync(await api.Client.GetStringAsync($"/orders/{SequentialIds.At(1)}", Cancellation));
    }

    [Fact]
    public async Task Invalid_order()
    {
        await using var api = await StartAsync();
        using var response = await api.PostAsync("""{"customer":" ","amount":0}""");

        await Golden.MatchAsync(await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task Order_not_found()
    {
        await using var api = await StartAsync();
        using var response = await api.Client.GetAsync($"/orders/{SequentialIds.At(1)}", Cancellation);

        await Golden.MatchAsync(await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task OpenApi()
    {
        await using var api = await StartAsync();

        await Golden.MatchAsync(await api.Client.GetStringAsync("/openapi/v1.json", Cancellation));
    }

    // Compared before it is stored: jsonb does not keep the text as written.
    [Fact]
    public Task Order_created_message() => MatchMessageAsync(new OrderCreated(
        MessageId: SequentialIds.At(2),
        OrderId: SequentialIds.At(1),
        OccurredAt: Now));

    [Fact]
    public Task Order_status_changed_message() => MatchMessageAsync(new OrderStatusChanged(
        MessageId: SequentialIds.At(3),
        OrderId: SequentialIds.At(1),
        Status: "Processing",
        Version: 2,
        OccurredAt: Now));

    private static async Task MatchMessageAsync(IntegrationEvent integrationEvent, [CallerMemberName] string name = "")
    {
        var message = OutboxMessage.From(integrationEvent);

        await Golden.MatchAsync(
            JsonSerializer.Serialize(
                new
                {
                    message.Id,
                    message.CorrelationId,
                    message.EventType,
                    message.OccurredAt,
                    Payload = JsonNode.Parse(message.Payload),
                },
                JsonSerializerOptions.Web),
            name);
    }

    private Task<OrdersApi> StartAsync() => OrdersApi.StartAsync(postgres, services => services
        .AddSingleton<TimeProvider>(new FixedClock(Now))
        .AddSingleton<IIdGenerator>(new SequentialIds()));

    private sealed class SequentialIds : IIdGenerator
    {
        private int _last;

        public static Guid At(int position) => Guid.Parse($"0193c8f2-7a1e-7c3b-9d54-{position:d12}");

        public Guid Create(DateTimeOffset instant) => At(Interlocked.Increment(ref _last));
    }
}
