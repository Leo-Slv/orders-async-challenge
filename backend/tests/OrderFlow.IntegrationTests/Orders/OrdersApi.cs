using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Domain;
using OrderFlow.IntegrationTests.Api;

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>The real API over a database of its own. The broker is always unreachable.</summary>
internal sealed class OrdersApi : IAsyncDisposable
{
    private readonly ApiFactory _factory;

    private OrdersApi(
        string connectionString,
        Action<IServiceCollection>? replaceServices,
        (string Name, string Value)[] settings)
    {
        _factory = new ApiFactory(
            postgresPort: 1, rabbitMqPort: 1, [("ConnectionStrings:OrderFlow", connectionString), .. settings])
        {
            ReplaceServices = replaceServices,
        };
        Client = _factory.CreateClient();
        Database = NpgsqlDataSource.Create(connectionString);
    }

    public HttpClient Client { get; }

    public NpgsqlDataSource Database { get; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static async Task<OrdersApi> StartAsync(
        PostgresServer postgres,
        Action<IServiceCollection>? replaceServices = null,
        params (string Name, string Value)[] settings) =>
        new(await postgres.CreateMigratedDatabaseAsync(), replaceServices, settings);

    public AsyncServiceScope CreateScope() => _factory.Services.CreateAsyncScope();

    public Task<HttpResponseMessage> PostAsync(string body) =>
        PostAsync(Encoding.UTF8.GetBytes(body), "application/json");

    public Task<HttpResponseMessage> PostAsync(byte[] body, string? contentType)
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = contentType is null ? null : MediaTypeHeaderValue.Parse(contentType);

        return Client.PostAsync("/orders", content, Cancellation);
    }

    /// <summary>Creates a valid order and returns the body of the response.</summary>
    public async Task<string> CreateOrderAsync(string customer = "Maria Silva")
    {
        using var response = await PostAsync(
            $$"""{ "customer": "{{customer}}", "product": "Teclado", "amount": 199.90 }""");
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        ((int)response.StatusCode).Should().Be(201, body);

        return body;
    }

    /// <summary>Takes an order through every status, each in its own transaction, as the worker will do.</summary>
    public async Task ProcessOrderAsync(Guid id, DateTimeOffset startedAt, DateTimeOffset completedAt)
    {
        await ChangeOrderAsync(id, order => order.StartProcessing(startedAt));
        await ChangeOrderAsync(id, order => order.Complete(completedAt));
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var command = Database.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    public async Task<(long Orders, long History, long Outbox)> CountRowsAsync()
    {
        await using var command = Database.CreateCommand(
            """
            SELECT (SELECT count(*) FROM orders.orders),
                   (SELECT count(*) FROM orders.order_status_history),
                   (SELECT count(*) FROM orders.outbox_messages)
            """);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        await reader.ReadAsync(Cancellation);

        return (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Database.DisposeAsync();
        await _factory.DisposeAsync();
    }

    private async Task ChangeOrderAsync(Guid id, Action<Order> change)
    {
        await using var scope = CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var order = (await orders.FindAsync(id, Cancellation))!;
        change(order);
        orders.Update(order);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Cancellation);
    }
}
