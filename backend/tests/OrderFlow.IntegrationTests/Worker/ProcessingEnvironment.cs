using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OrderFlow.Core.Modules.Messaging.Infrastructure;
using OrderFlow.IntegrationTests.Api;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>The real API and any number of real workers, over a database and a virtual host of their own.</summary>
internal sealed class ProcessingEnvironment : IAsyncDisposable
{
    public const string Exchange = "orderflow.events";
    public const string RoutingKey = "orders.order-created";
    public const string ProcessingQueue = "orderflow.order-processing";
    public const string FailedQueue = "orderflow.order-processing.failed";

    /// <summary>Only the times change, so that the tests do not wait for minutes.</summary>
    public static readonly DeliveryPolicy ShortDelays = new()
    {
        RetryDelays = [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)],
        TransferFailurePause = TimeSpan.FromMilliseconds(100),
        OutboxPollInterval = TimeSpan.FromMilliseconds(50),
        FirstPublishPause = TimeSpan.FromMilliseconds(200),
        OutboxLease = TimeSpan.FromSeconds(15),
    };

    private readonly string _connectionString;
    private readonly string _virtualHost;
    private readonly int _brokerPort;
    private readonly TimeProvider _clock = new FastClock();
    private readonly List<WorkerNode> _workers = [];
    private ApiFactory? _api;
    private HttpClient? _client;
    private IConnection? _connection;
    private IChannel? _channel;

    private ProcessingEnvironment(string connectionString, int brokerPort, string virtualHost)
    {
        (_connectionString, _brokerPort, _virtualHost) = (connectionString, brokerPort, virtualHost);
        Database = NpgsqlDataSource.Create(connectionString);
    }

    public string ConnectionString => _connectionString;

    public NpgsqlDataSource Database { get; }

    /// <summary>Where the API and the workers started from now on send their traces. Empty, they have no tracing.</summary>
    public string TracingEndpoint { get; set; } = "";

    /// <summary>The API, on a real port.</summary>
    public HttpClient Client => _client ?? throw new InvalidOperationException("The API is not running.");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static async Task<ProcessingEnvironment> StartAsync(PostgresServer postgres, RabbitMqServer broker)
    {
        var environment = await CreateWithoutApiAsync(postgres, broker);
        environment.StartApi();

        return environment;
    }

    /// <summary>For the tests that stop the broker.</summary>
    public static async Task<ProcessingEnvironment> StartAsync(PostgresServer postgres, int brokerPort)
    {
        var environment = new ProcessingEnvironment(
            await postgres.CreateMigratedDatabaseAsync(), brokerPort, virtualHost: "/");
        environment.StartApi();

        return environment;
    }

    public static async Task<ProcessingEnvironment> CreateWithoutApiAsync(
        PostgresServer postgres,
        RabbitMqServer broker) =>
        new(await postgres.CreateMigratedDatabaseAsync(), broker.Port, await broker.CreateVirtualHostAsync());

    public void StartApi(Action<IServiceCollection>? replaceServices = null)
    {
        _api = new ApiFactory(
            postgresPort: 1,
            _brokerPort,
            ("ConnectionStrings:OrderFlow", _connectionString),
            ("RabbitMq:VirtualHost", _virtualHost),
            ("OTEL_EXPORTER_OTLP_ENDPOINT", TracingEndpoint))
        {
            ReplaceServices = replaceServices,
        };
        _api.UseKestrel(port: 0);
        _client = _api.CreateClient();
    }

    /// <summary>Stops the host in an orderly way, as SIGTERM does.</summary>
    public async Task StopApiAsync()
    {
        _client?.Dispose();
        _client = null;
        if (_api is not null)
        {
            await _api.DisposeAsync();
            _api = null;
        }
    }

    public async Task<WorkerNode> StartWorkerAsync(
        DeliveryPolicy? policy = null,
        bool realTime = false,
        int concurrency = 20,
        Action<IServiceCollection>? replaceServices = null,
        bool waitUntilReady = true)
    {
        var database = new NpgsqlConnectionStringBuilder(_connectionString);
        var databaseProxy = new TcpProxy(database.Port);
        (database.Host, database.Port) = ("127.0.0.1", databaseProxy.Port);
        var proxy = new TcpProxy(_brokerPort);
        var factory = new WorkerFactory(
            postgresPort: 1,
            proxy.Port,
            ("ConnectionStrings:OrderFlow", database.ConnectionString),
            ("RabbitMq:VirtualHost", _virtualHost),
            ("Messaging:ConsumerConcurrency", concurrency.ToString()),
            ("OTEL_EXPORTER_OTLP_ENDPOINT", TracingEndpoint))
        {
            ReplaceServices = services =>
            {
                services.AddSingleton(policy ?? ShortDelays);
                if (!realTime)
                {
                    services.AddSingleton(_clock);
                }

                replaceServices?.Invoke(services);
            },
        };
        var worker = new WorkerNode(factory, proxy, databaseProxy);
        _workers.Add(worker);
        if (waitUntilReady)
        {
            await Eventually.TrueAsync(worker.IsReadyAsync, "the worker must connect to its dependencies");
        }

        return worker;
    }

    public async Task<Guid> CreateOrderAsync()
    {
        using var response = await Client.PostAsJsonAsync(
            "/orders", new { customer = "Maria Silva", product = "Teclado", amount = 199.90m }, Cancellation);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("id").GetGuid();
    }

    /// <summary>The statuses that the API shows, from first to last.</summary>
    public async Task<List<(string Status, DateTimeOffset OccurredAt)>> GetHistoryAsync(Guid orderId)
    {
        var order = await Client.GetFromJsonAsync<JsonElement>($"/orders/{orderId}", Cancellation);

        return
        [
            .. order.GetProperty("history").EnumerateArray().Select(change =>
                (change.GetProperty("status").GetString()!, change.GetProperty("occurredAt").GetDateTimeOffset())),
        ];
    }

    public async Task WaitForStatusAsync(Guid orderId, string status) => await Eventually.TrueAsync(
        async () => (await GetHistoryAsync(orderId))[^1].Status == status, $"the order must reach {status}");

    /// <summary>
    /// Each status once, the message completed once, one event for the creation and one for each change, and
    /// nothing sent to the failed queue.
    /// </summary>
    public async Task AssertProcessedOnceAsync(Guid orderId)
    {
        await WaitForStatusAsync(orderId, "Completed");
        (await GetHistoryAsync(orderId)).Select(change => change.Status)
            .Should().Equal("Pending", "Processing", "Completed");
        await Eventually.TrueAsync(
            async () => await CountAsync("orders.inbox_messages", $"message_id = '{await GetMessageIdAsync(orderId)}'") == 1,
            "the completion must be in the inbox");
        (await ScalarAsync(
            $"""
            SELECT string_agg(
                concat_ws(' ', event_type, payload->>'status', payload->>'version'), ', '
                ORDER BY payload->>'version' NULLS FIRST)
            FROM orders.outbox_messages
            WHERE correlation_id = '{orderId}'
            """)).Should().Be("OrderCreated, OrderStatusChanged Processing 2, OrderStatusChanged Completed 3");
        (await GetFailedAsync()).Should().BeNull();
    }

    /// <summary>The id of the message that announced the creation of the order.</summary>
    public async Task<Guid> GetMessageIdAsync(Guid orderId) => (Guid)(await ScalarAsync(
        $"SELECT id FROM orders.outbox_messages WHERE {OrderCreatedOf(orderId)}"))!;

    /// <summary>The condition that finds, in the outbox, the message that announced the creation of the order.</summary>
    public static string OrderCreatedOf(Guid orderId) =>
        $"correlation_id = '{orderId}' AND event_type = 'OrderCreated'";

    public async Task<long> CountAsync(string table, string condition = "true") =>
        (long)(await ScalarAsync($"SELECT count(*) FROM {table} WHERE {condition}"))!;

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var command = Database.CreateCommand(sql);
        return await command.ExecuteScalarAsync(Cancellation);
    }

    public int BrokerPort => _brokerPort;

    /// <param name="port">Another path to the broker, such as a proxy.</param>
    public Task<IConnection> OpenConnectionAsync(int? port = null) =>
        RabbitMqServer.ConnectAsync(port ?? _brokerPort, _virtualHost);

    /// <summary>A channel of the test, where publishing waits for the confirmation. It opens again if an error closed it.</summary>
    public async Task<IChannel> GetChannelAsync()
    {
        if (_connection is not { IsOpen: true })
        {
            _connection = await OpenConnectionAsync();
        }

        if (_channel is not { IsOpen: true })
        {
            _channel = await _connection.CreateChannelAsync(new CreateChannelOptions(true, true), Cancellation);
        }

        return _channel;
    }

    public async Task PublishAsync(string body, BasicProperties? properties = null)
    {
        var channel = await GetChannelAsync();
        await channel.BasicPublishAsync(
            Exchange, RoutingKey, mandatory: true, properties ?? new BasicProperties(), Encoding.UTF8.GetBytes(body), Cancellation);
    }

    public static string CreateBody(Guid messageId, Guid orderId, string eventType = "OrderCreated") =>
        $$$"""{"messageId":"{{{messageId}}}","correlationId":"{{{orderId}}}","eventType":"{{{eventType}}}","occurredAt":"2026-12-15T13:45:30Z","payload":{"orderId":"{{{orderId}}}"}}""";

    /// <summary>A queue that receives a copy of everything the relay publishes.</summary>
    public async Task<string> TapEventsAsync()
    {
        const string Name = "tap";
        var channel = await GetChannelAsync();
        await channel.ExchangeDeclareAsync(
            Exchange, ExchangeType.Topic, durable: true, cancellationToken: Cancellation);
        await channel.QueueDeclareAsync(
            Name, durable: true, exclusive: false, autoDelete: false, cancellationToken: Cancellation);
        await channel.QueueBindAsync(Name, Exchange, "#", cancellationToken: Cancellation);

        return Name;
    }

    /// <summary>Takes the next message, or null if there is none.</summary>
    public async Task<BasicGetResult?> TakeAsync(string queue)
    {
        var channel = await GetChannelAsync();
        try
        {
            return await channel.BasicGetAsync(queue, autoAck: true, Cancellation);
        }
        catch (OperationInterruptedException exception)
            when (exception.ShutdownReason?.ReplyCode == Constants.NotFound)
        {
            // The queue does not exist yet.
            return null;
        }
    }

    public Task<BasicGetResult?> GetFailedAsync() => TakeAsync(FailedQueue);

    public async Task<BasicGetResult> WaitForFailedAsync()
    {
        BasicGetResult? failed = null;
        await Eventually.TrueAsync(
            async () => (failed = await GetFailedAsync()) is not null, "the message must reach the failed queue");

        return failed!;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var worker in _workers)
        {
            await worker.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        await StopApiAsync();
        await Database.DisposeAsync();
    }
}

/// <summary>One worker and its own paths to the broker and to the database.</summary>
internal sealed class WorkerNode : IAsyncDisposable
{
    private readonly WorkerFactory _factory;
    private readonly HttpClient _client;
    private readonly TcpProxy _databaseProxy;

    public WorkerNode(WorkerFactory factory, TcpProxy proxy, TcpProxy databaseProxy)
    {
        _factory = factory;
        Proxy = proxy;
        _databaseProxy = databaseProxy;
        _client = factory.CreateClient();
    }

    /// <summary>The path to the broker.</summary>
    public TcpProxy Proxy { get; }

    /// <summary>From here on the worker can do nothing, as if its machine had gone down.</summary>
    public void CutOff()
    {
        Proxy.Cut();
        _databaseProxy.Cut();
    }

    public async Task<bool> IsReadyAsync()
    {
        using var response = await _client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        return response.StatusCode == HttpStatusCode.OK;
    }

    /// <summary>Stops the host in an orderly way, as SIGTERM does.</summary>
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        Proxy.Dispose();
        _databaseProxy.Dispose();
    }
}
