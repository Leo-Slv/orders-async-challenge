using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.IntegrationTests.Orders;
using OrderFlow.IntegrationTests.Worker;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace OrderFlow.IntegrationTests.Messaging;

/// <summary>The notifications queue and its consumer, in a host that has nothing else of the API.</summary>
public sealed class NotificationConsumerTests(PostgresServer postgres, RabbitMqServer broker)
{
    private const string Exchange = "orderflow.events";
    private const string RoutingKey = "orders.order-status-changed";
    private const string Queue = "orderflow.order-notifications";
    private const string EventType = "OrderStatusChanged";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Worker_publishes_to_the_queue_before_any_api_exists()
    {
        var virtualHost = await broker.CreateVirtualHostAsync();
        var database = await postgres.CreateMigratedDatabaseAsync();
        var changed = new OrderStatusChanged(Guid.NewGuid(), Guid.NewGuid(), "Processing", 2, DateTimeOffset.UtcNow);
        await using (var context = PostgresServer.CreateContext(database))
        {
            context.Add(OutboxMessage.From(changed));
            await context.SaveChangesAsync(Cancellation);
        }

        await using var connection = await RabbitMqServer.ConnectAsync(broker.Port, virtualHost);
        await using (var worker = new WorkerFactory(
            postgresPort: 1,
            broker.Port,
            ("ConnectionStrings:OrderFlow", database),
            ("RabbitMq:VirtualHost", virtualHost)))
        {
            using var client = worker.CreateClient();
            await Eventually.TrueAsync(
                async () => await CountReadyAsync(connection, Queue) == 1, "the event must wait for the API");
        }

        await AssertQueueDefinitionAsync(connection);
        (await TakeAsync(connection, Queue))!.BasicProperties.MessageId.Should().Be(changed.MessageId.ToString());
        // The worker has stopped, so whatever it had received is in one of these.
        (await TakeAsync(connection, ProcessingEnvironment.ProcessingQueue)).Should().BeNull();
        (await TakeAsync(connection, ProcessingEnvironment.FailedQueue)).Should().BeNull();
    }

    [Fact]
    public async Task Consumer_creates_only_its_own_queue()
    {
        await using var environment = await StartAsync((_, _) => Task.CompletedTask);

        await AssertQueueDefinitionAsync(environment.Connection);
        (await CountReadyAsync(environment.Connection, ProcessingEnvironment.ProcessingQueue)).Should().BeNull();
        (await CountReadyAsync(environment.Connection, ProcessingEnvironment.FailedQueue)).Should().BeNull();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"messageId":"0193c8f2-7a1e-7c3b-9d54-000000000001"}""")]
    public Task Unreadable_message_is_discarded(string body) => AssertDiscardedAsync(body, handlings: 0);

    [Fact]
    public Task Message_of_an_unknown_type_is_discarded() =>
        AssertDiscardedAsync(CreateBody(Guid.NewGuid(), "SomethingElse"), handlings: 0);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Message_that_fails_is_discarded_without_a_retry(bool permanent)
    {
        var failing = Guid.NewGuid();

        await AssertDiscardedAsync(CreateBody(failing), handlings: 1, failing, permanent);
    }

    [Fact]
    public async Task Ten_messages_are_handled_at_the_same_time()
    {
        var handling = 0;
        var handled = 0;
        var release = new TaskCompletionSource();
        await using var environment = await StartAsync(async (_, cancellationToken) =>
        {
            Interlocked.Increment(ref handling);
            await release.Task.WaitAsync(cancellationToken);
            Interlocked.Increment(ref handled);
        });

        for (var i = 0; i < 11; i++)
        {
            await environment.PublishAsync(CreateBody(Guid.NewGuid()));
        }

        await Eventually.TrueAsync(
            async () => Volatile.Read(ref handling) == 10 && await CountReadyAsync(environment.Connection, Queue) == 1,
            "ten must be in progress and the other one still in the queue");
        release.SetResult();
        await Eventually.TrueAsync(() => Task.FromResult(Volatile.Read(ref handled) == 11), "all must be handled");
    }

    [Fact]
    public async Task Message_interrupted_by_the_shutdown_returns_to_the_queue()
    {
        var started = new TaskCompletionSource();
        await using var environment = await StartAsync(async (_, cancellationToken) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        });
        var body = CreateBody(Guid.NewGuid());
        await environment.PublishAsync(body);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        await environment.StopAsync();

        var returned = await TakeAsync(environment.Connection, Queue);
        returned.Should().NotBeNull();
        Encoding.UTF8.GetString(returned.Body.Span).Should().Be(body);
    }

    [Fact]
    public async Task Consumer_subscribes_again_after_the_queue_is_deleted()
    {
        var handled = new ConcurrentQueue<Guid>();
        await using var environment = await StartAsync((message, _) =>
        {
            handled.Enqueue(message.MessageId);
            return Task.CompletedTask;
        });
        await using (var channel = await environment.Connection.CreateChannelAsync(cancellationToken: Cancellation))
        {
            await channel.QueueDeleteAsync(Queue, ifUnused: false, ifEmpty: false, cancellationToken: Cancellation);
        }

        // A new session only begins after a pause, so the interruption is seen.
        await environment.WaitForHealthAsync(HealthStatus.Degraded);
        await environment.WaitForHealthAsync(HealthStatus.Healthy);
        await AssertHandledAsync(environment, handled);
    }

    [Fact]
    public async Task Consumer_recovers_and_reports_its_health_when_the_broker_goes_away_and_returns()
    {
        var handled = new ConcurrentQueue<Guid>();
        await using var environment = await StartAsync((message, _) =>
        {
            handled.Enqueue(message.MessageId);
            return Task.CompletedTask;
        });

        environment.Proxy.Cut();
        // Degraded, and not Unhealthy: the API keeps serving the orders.
        await environment.WaitForHealthAsync(HealthStatus.Degraded);

        environment.Proxy.Restore();
        await environment.WaitForHealthAsync(HealthStatus.Healthy);
        await AssertHandledAsync(environment, handled);
    }

    /// <summary>The message disappears, and the next one is handled.</summary>
    private async Task AssertDiscardedAsync(string body, int handlings, Guid? failing = null, bool permanent = false)
    {
        var handled = new ConcurrentQueue<Guid>();
        await using var environment = await StartAsync((message, _) =>
        {
            handled.Enqueue(message.MessageId);

            return message.MessageId != failing ? Task.CompletedTask
                : permanent ? throw new PermanentMessageException("test", "Permanent.")
                : throw new InvalidOperationException("Transient.");
        });
        await environment.PublishAsync(body);

        var next = await AssertHandledAsync(environment, handled);

        // Once stopped, anything not acknowledged would be in the queue again.
        await environment.StopAsync();
        (await CountReadyAsync(environment.Connection, Queue)).Should().Be(0);
        handled.Where(id => id != next).Should().HaveCount(handlings);
        (await CountReadyAsync(environment.Connection, ProcessingEnvironment.FailedQueue)).Should().BeNull();
    }

    private static async Task<Guid> AssertHandledAsync(
        NotificationEnvironment environment,
        ConcurrentQueue<Guid> handled)
    {
        var messageId = Guid.NewGuid();
        await environment.PublishAsync(CreateBody(messageId));
        await Eventually.TrueAsync(
            () => Task.FromResult(handled.Contains(messageId)), "the healthy message must be handled");

        return messageId;
    }

    /// <summary>The broker refuses to declare again a queue whose properties or arguments are not exactly the same.</summary>
    private static async Task AssertQueueDefinitionAsync(IConnection connection)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Cancellation);
        var declaring = () => channel.QueueDeclareAsync(
            Queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum", ["x-message-ttl"] = 60_000 },
            cancellationToken: Cancellation);

        await declaring.Should().NotThrowAsync();
    }

    /// <returns>Null when the queue does not exist.</returns>
    private static async Task<uint?> CountReadyAsync(IConnection connection, string queue)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Cancellation);
        try
        {
            return (await channel.QueueDeclarePassiveAsync(queue, Cancellation)).MessageCount;
        }
        catch (OperationInterruptedException exception)
            when (exception.ShutdownReason?.ReplyCode == Constants.NotFound)
        {
            return null;
        }
    }

    private static async Task<BasicGetResult?> TakeAsync(IConnection connection, string queue)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Cancellation);

        return await channel.BasicGetAsync(queue, autoAck: true, Cancellation);
    }

    private static string CreateBody(Guid messageId, string eventType = EventType) => JsonSerializer.Serialize(
        new
        {
            messageId,
            correlationId = Guid.NewGuid(),
            eventType,
            occurredAt = DateTimeOffset.UtcNow,
            payload = new { },
        });

    private async Task<NotificationEnvironment> StartAsync(Func<ReceivedMessage, CancellationToken, Task> handle)
    {
        var virtualHost = await broker.CreateVirtualHostAsync();
        var environment = new NotificationEnvironment(
            await RabbitMqServer.ConnectAsync(broker.Port, virtualHost),
            new TcpProxy(broker.Port),
            virtualHost,
            new TestHandler(handle));
        await environment.StartAsync();

        return environment;
    }

    private sealed class TestHandler(Func<ReceivedMessage, CancellationToken, Task> handle) : IMessageHandler
    {
        public Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken) =>
            handle(message, cancellationToken);
    }

    /// <summary>A host with the consumer, which reaches the broker through a proxy, and a connection of the test.</summary>
    private sealed class NotificationEnvironment : IAsyncDisposable
    {
        private readonly IHost _host;

        public NotificationEnvironment(
            IConnection connection,
            TcpProxy proxy,
            string virtualHost,
            IMessageHandler handler)
        {
            (Connection, Proxy) = (connection, proxy);
            var builder = Host.CreateEmptyApplicationBuilder(settings: null);
            // There is no Messaging:ConsumerConcurrency: only the worker has it.
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "127.0.0.1",
                ["RabbitMq:Port"] = proxy.Port.ToString(),
                ["RabbitMq:VirtualHost"] = virtualHost,
                ["RabbitMq:Username"] = WorkerFactory.Username,
                ["RabbitMq:Password"] = WorkerFactory.Password,
            });
            builder.Services.AddMessagingModule(builder.Configuration);
            builder.Services.AddNotificationConsumer();
            builder.Services.AddKeyedSingleton(EventType, handler);
            builder.Services.AddHealthChecks().AddNotificationConsumerHealthCheck();
            _host = builder.Build();
        }

        public IConnection Connection { get; }

        public TcpProxy Proxy { get; }

        public async Task StartAsync()
        {
            await _host.StartAsync(Cancellation);
            await WaitForHealthAsync(HealthStatus.Healthy);
        }

        public Task StopAsync() => _host.StopAsync(Cancellation);

        public Task WaitForHealthAsync(HealthStatus status) => Eventually.TrueAsync(
            async () =>
            {
                var report = await _host.Services.GetRequiredService<HealthCheckService>()
                    .CheckHealthAsync(Cancellation);
                return report.Entries.Should().ContainKey("order-notifications").WhoseValue.Status == status;
            },
            $"the consumer must become {status}");

        public async Task PublishAsync(string body)
        {
            await using var channel = await Connection.CreateChannelAsync(
                new CreateChannelOptions(true, true), Cancellation);
            await channel.BasicPublishAsync(
                Exchange, RoutingKey, mandatory: true, new BasicProperties(), Encoding.UTF8.GetBytes(body), Cancellation);
        }

        public async ValueTask DisposeAsync()
        {
            await _host.StopAsync(CancellationToken.None);
            // The connection of the module can only be disposed asynchronously.
            await ((IAsyncDisposable)_host).DisposeAsync();
            Proxy.Dispose();
            await Connection.DisposeAsync();
        }
    }
}
