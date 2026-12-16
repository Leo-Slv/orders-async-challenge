using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.IntegrationTests.Api;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using OrderFlow.IntegrationTests.Worker;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Realtime;

/// <summary>From the change saved by the worker to the clients connected to the API.</summary>
public sealed class RealtimeTests(PostgresServer postgres, RabbitMqServer broker)
{
    private const string NotificationsQueue = "orderflow.order-notifications";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_client_is_notified_of_each_change_and_already_reads_it_from_the_api()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var worker = await environment.StartWorkerAsync();
        var reads = new ConcurrentQueue<(int Notified, int Read)>();
        await using var first = await HubClient.ConnectAsync(environment.Client, async notification =>
            reads.Enqueue((notification.Version, await ReadVersionAsync(environment, notification.OrderId))));
        await using var second = await HubClient.ConnectAsync(environment.Client);

        var orderId = await environment.CreateOrderAsync();

        await first.AssertNotifiedAsync(orderId);
        await second.AssertNotifiedAsync(orderId);
        reads.Should().HaveCount(2).And.OnlyContain(read => read.Read >= read.Notified);
        await environment.AssertProcessedOnceAsync(orderId);
        // Once the worker stops, an event that had reached the queue of the orders would be in one of these.
        await worker.DisposeAsync();
        (await environment.TakeAsync(ProcessingEnvironment.ProcessingQueue)).Should().BeNull();
        (await environment.GetFailedAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Events_published_before_the_api_exists_do_not_get_in_the_way_when_it_starts()
    {
        await using var environment = await ProcessingEnvironment.CreateWithoutApiAsync(postgres, broker);
        // Only to create the order: this one never reaches the broker.
        await using (var isolated = new ApiFactory(
            postgresPort: 1, rabbitMqPort: 1, ("ConnectionStrings:OrderFlow", environment.ConnectionString)))
        {
            using var client = isolated.CreateClient();
            using var response = await client.PostAsJsonAsync(
                "/orders", new { customer = "Maria Silva", product = "Teclado", amount = 199.90m }, Cancellation);
            response.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        await environment.StartWorkerAsync();
        await Eventually.TrueAsync(
            async () => await environment.CountAsync("orders.outbox_messages", "published_at IS NOT NULL") == 3,
            "the order must be processed and its events published");
        (await environment.CountAsync("orders.outbox_messages")).Should().Be(3);
        (await CountReadyAsync(environment)).Should().Be(2, "the events wait for the API");

        using var problems = new ProblemLog();
        environment.StartApi(services => services.AddSingleton<ILoggerProvider>(problems));
        await Eventually.TrueAsync(
            async () => await CountReadyAsync(environment) == 0, "the API must consume the old events");
        await using var hub = await HubClient.ConnectAsync(environment.Client);
        var orderId = await environment.CreateOrderAsync();

        await hub.AssertNotifiedAsync(orderId);
        problems.Messages.Should().BeEmpty();
        await environment.StopApiAsync();
        (await environment.TakeAsync(NotificationsQueue)).Should().BeNull("everything must have been acknowledged");
    }

    [Fact]
    public async Task Notifications_and_health_come_back_with_the_broker_without_restarting_the_api()
    {
        var port = FreePort.Find();
        await using var container = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithPortBinding(port, RabbitMqBuilder.RabbitMqPort)
            .WithUsername(WorkerFactory.Username)
            .WithPassword(WorkerFactory.Password)
            .Build();
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, port);
        await environment.StartWorkerAsync(waitUntilReady: false);
        // The hub does not depend on the broker.
        await using var hub = await HubClient.ConnectAsync(environment.Client);
        var connectionLost = false;
        hub.Connection.Closed += _ =>
        {
            connectionLost = true;
            return Task.CompletedTask;
        };
        await WaitForHealthAsync(environment, "Degraded");

        await container.StartAsync(Cancellation);
        await WaitForHealthAsync(environment, "Healthy");
        await hub.AssertNotifiedAsync(await environment.CreateOrderAsync());

        await container.StopAsync(Cancellation);
        await WaitForHealthAsync(environment, "Degraded");
        var createdWithoutBroker = await environment.CreateOrderAsync();

        await container.StartAsync(Cancellation);
        await WaitForHealthAsync(environment, "Healthy");
        await hub.AssertNotifiedAsync(createdWithoutBroker);
        await hub.AssertNotifiedAsync(await environment.CreateOrderAsync());
        connectionLost.Should().BeFalse("the browser stays connected all along");
    }

    [Fact]
    public async Task Order_status_notification()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await WaitForHealthAsync(environment, "Healthy");
        // Without the SignalR client, which would hide the text that the browser receives.
        using var socket = new ClientWebSocket();
        var address = new UriBuilder(new Uri(environment.Client.BaseAddress!, HubClient.AuthenticatedPath))
        {
            Scheme = "ws",
        }.Uri;
        await socket.ConnectAsync(address, Cancellation);
        await socket.SendAsync(
            Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"),
            WebSocketMessageType.Text,
            endOfMessage: true,
            Cancellation);
        (await ReadRecordAsync(socket)).Should().Be("{}", "the hub accepts the handshake");

        await PublishAsync(
            environment, """{"orderId":"0193c8f2-7a1e-7c3b-9d54-000000000001","status":"Processing","version":2}""");

        string record;
        do
        {
            record = await ReadRecordAsync(socket);
        }
        while (record == """{"type":6}""");

        using var invocation = JsonDocument.Parse(record);
        invocation.RootElement.GetProperty("target").GetString().Should().Be("OrderStatusChanged");
        await Golden.MatchAsync(
            invocation.RootElement.GetProperty("arguments").EnumerateArray().Should().ContainSingle().Subject.GetRawText());
    }

    [Fact]
    public async Task Invalid_payloads_are_discarded_and_the_next_notification_arrives()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await WaitForHealthAsync(environment, "Healthy");
        await using var hub = await HubClient.ConnectAsync(environment.Client);
        var orderId = Guid.NewGuid();
        string[] invalid =
        [
            "{}",
            "null",
            "[]",
            $$"""{"orderId":"{{orderId}}"}""",
            """{"version":2}""",
            """{"orderId":"not an id","version":2}""",
            $$"""{"orderId":"{{orderId}}","version":"2"}""",
            $$"""{"orderId":"{{orderId}}","version":null}""",
        ];

        foreach (var payload in invalid)
        {
            await PublishAsync(environment, payload);
        }

        await PublishAsync(environment, $$"""{"orderId":"{{orderId}}","status":"Completed","version":3}""");

        await Eventually.TrueAsync(() => Task.FromResult(hub.Received.Count > 0), "the valid one must arrive");
        // Once the API stops, nothing is still being handled, and what was not acknowledged is in the queue.
        await environment.StopApiAsync();
        (await environment.TakeAsync(NotificationsQueue)).Should().BeNull();
        hub.Received.Should().Equal(new HubClient.Notification(orderId, 3));
    }

    /// <summary>Reads up to the character that ends each message of SignalR.</summary>
    private static async Task<string> ReadRecordAsync(ClientWebSocket socket)
    {
        var record = new List<byte>();
        var next = new byte[1];
        while (true)
        {
            var received = await socket.ReceiveAsync(next.AsMemory(), Cancellation);
            received.MessageType.Should().Be(WebSocketMessageType.Text);
            if (received.Count == 0)
            {
                continue;
            }

            if (next[0] == 0x1e)
            {
                return Encoding.UTF8.GetString([.. record]);
            }

            record.Add(next[0]);
        }
    }

    private static async Task<int> ReadVersionAsync(ProcessingEnvironment environment, Guid orderId)
    {
        var order = await environment.Client.GetFromJsonAsync<JsonElement>($"/orders/{orderId}", Cancellation);

        return order.GetProperty("version").GetInt32();
    }

    /// <summary>The status of the whole API and of the consumer, which are the same as long as the database works.</summary>
    private static Task WaitForHealthAsync(ProcessingEnvironment environment, string status) => Eventually.TrueAsync(
        async () =>
        {
            using var response = await environment.Client.GetAsync("/health/ready", Cancellation);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var report = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
            var consumer = report.GetProperty("checks").EnumerateArray()
                .Single(check => check.GetProperty("name").GetString() == "order-notifications");

            return report.GetProperty("status").GetString() == status
                && consumer.GetProperty("status").GetString() == status;
        },
        $"the API must become {status}");

    private static async Task<uint> CountReadyAsync(ProcessingEnvironment environment) =>
        (await (await environment.GetChannelAsync()).QueueDeclarePassiveAsync(NotificationsQueue, Cancellation))
            .MessageCount;

    private static async Task PublishAsync(ProcessingEnvironment environment, string payload)
    {
        var body =
            $$$"""{"messageId":"{{{Guid.NewGuid()}}}","correlationId":"{{{Guid.NewGuid()}}}","eventType":"OrderStatusChanged","occurredAt":"2026-12-15T13:45:30Z","payload":{{{payload}}}}""";
        await (await environment.GetChannelAsync()).BasicPublishAsync(
            ProcessingEnvironment.Exchange,
            "orders.order-status-changed",
            mandatory: true,
            new BasicProperties(),
            Encoding.UTF8.GetBytes(body),
            Cancellation);
    }

    /// <summary>Keeps what the API logs as a warning or worse.</summary>
    private sealed class ProblemLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Messages.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }
}
