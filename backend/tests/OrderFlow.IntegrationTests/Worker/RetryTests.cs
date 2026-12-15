using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using RabbitMQ.Client;

namespace OrderFlow.IntegrationTests.Worker;

public sealed class RetryTests(PostgresServer postgres, RabbitMqServer broker)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Message_that_always_fails_ends_in_the_failed_queue_without_stopping_the_others()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        // The first retry waits long enough for the healthy order to be completed in the meantime.
        var policy = ProcessingEnvironment.ShortDelays with
        {
            RetryDelays = [TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(400)],
        };
        var failingOrder = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var attempts = new ConcurrentQueue<long>();
        await environment.StartWorkerAsync(policy, replaceServices: InterceptedHandler.Replace(
            (real, message, cancellationToken) =>
            {
                if (message.CorrelationId != failingOrder)
                {
                    return real.HandleAsync(message, cancellationToken);
                }

                attempts.Enqueue(Stopwatch.GetTimestamp());
                throw new InvalidOperationException("internal detail");
            }));
        var body = ProcessingEnvironment.CreateBody(messageId, failingOrder);

        await environment.PublishAsync(body, new BasicProperties
        {
            MessageId = messageId.ToString(),
            CorrelationId = failingOrder.ToString(),
            Type = "OrderCreated",
            Headers = new Dictionary<string, object?> { ["traceparent"] = "original" },
        });
        await Eventually.TrueAsync(() => Task.FromResult(attempts.Count == 1), "the first attempt must happen");
        await environment.AssertProcessedOnceAsync(await environment.CreateOrderAsync());
        attempts.Should().ContainSingle("the healthy order must not wait for the retries");

        var failed = await environment.WaitForFailedAsync();

        var instants = attempts.ToArray();
        instants.Should().HaveCount(3);
        Stopwatch.GetElapsedTime(instants[0], instants[1]).Should().BeGreaterThan(TimeSpan.FromSeconds(9.9));
        Stopwatch.GetElapsedTime(instants[1], instants[2]).Should().BeGreaterThan(TimeSpan.FromSeconds(0.39));
        Encoding.UTF8.GetString(failed.Body.Span).Should().Be(body);
        failed.BasicProperties.MessageId.Should().Be(messageId.ToString());
        failed.BasicProperties.CorrelationId.Should().Be(failingOrder.ToString());
        failed.BasicProperties.Type.Should().Be("OrderCreated");
        failed.BasicProperties.Persistent.Should().BeTrue();
        var headers = failed.BasicProperties.Headers!;
        headers["orderflow-attempt"].Should().Be(3);
        TextOf(headers["orderflow-failure-reason"]).Should().Be("attempts_exhausted");
        TextOf(headers["orderflow-exception-type"]).Should().Be("System.InvalidOperationException");
        TextOf(headers["orderflow-failed-at"]).Should().EndWith("Z");
        TextOf(headers["traceparent"]).Should().Be("original");
        headers.Values.Select(TextOf).Should().NotContain(text => text.Contains("internal detail"));
        (await environment.CountAsync("orders.inbox_messages", $"message_id = '{messageId}'")).Should().Be(0);
    }

    public static TheoryData<string, string> PermanentFailures()
    {
        var id = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-000000000001");
        var otherId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-000000000002");
        var valid = ProcessingEnvironment.CreateBody(otherId, id);

        return new()
        {
            { "not json", "unreadable_message" },
            { "null", "unreadable_message" },
            { $$"""{"messageId":"{{id}}"}""", "unreadable_message" },
            { ProcessingEnvironment.CreateBody(otherId, id, "SomethingElse"), "unknown_event_type" },
            { valid.Replace("orderId", "other"), "invalid_payload" },
            { valid.Replace($"\"orderId\":\"{id}\"", $"\"orderId\":\"{otherId}\""), "correlation_mismatch" },
            { valid, "order_not_found" },
        };
    }

    [Theory]
    [MemberData(nameof(PermanentFailures))]
    public async Task Message_that_can_never_be_processed_goes_straight_to_the_failed_queue(string body, string reason)
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync();

        // Simply repeated, the expiration would later delete the copy.
        await environment.PublishAsync(body, new BasicProperties
        {
            MessageId = "original id",
            Expiration = "600000",
            UserId = WorkerFactory.Username,
        });

        var failed = await environment.WaitForFailedAsync();
        Encoding.UTF8.GetString(failed.Body.Span).Should().Be(body);
        failed.BasicProperties.MessageId.Should().Be("original id");
        failed.BasicProperties.IsExpirationPresent().Should().BeFalse();
        failed.BasicProperties.Headers!["orderflow-attempt"].Should().Be(1);
        TextOf(failed.BasicProperties.Headers["orderflow-failure-reason"]).Should().Be(reason);
        (await environment.CountAsync("orders.inbox_messages")).Should().Be(0);
    }

    [Theory]
    [InlineData(ProcessingEnvironment.FailedQueue, false)]
    [InlineData(ProcessingEnvironment.FailedQueue, true)]
    [InlineData("orderflow.order-processing.retry.200ms", false)]
    [InlineData("orderflow.order-processing.retry.200ms", true)]
    public async Task Message_is_kept_while_its_destination_is_unavailable(string destination, bool exists)
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var policy = ProcessingEnvironment.ShortDelays with
        {
            RetryDelays = destination == ProcessingEnvironment.FailedQueue ? [] : [TimeSpan.FromMilliseconds(200)],
        };
        var attempts = 0;
        var worker = await environment.StartWorkerAsync(policy, replaceServices: InterceptedHandler.Replace((_, _, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException();
        }));
        var connections = worker.Proxy.Accepted;
        var channel = await environment.GetChannelAsync();
        await channel.QueueDeleteAsync(destination, cancellationToken: Cancellation);
        if (exists)
        {
            await channel.QueueDeclareAsync(
                destination,
                durable: true,
                exclusive: false,
                autoDelete: false,
                new Dictionary<string, object?> { ["x-max-length"] = 0, ["x-overflow"] = "reject-publish" },
                cancellationToken: Cancellation);
        }

        var body = ProcessingEnvironment.CreateBody(Guid.NewGuid(), Guid.NewGuid());
        await environment.PublishAsync(body);

        if (exists)
        {
            // Each new attempt is the same message, returned because the queue refused the copy.
            await Eventually.TrueAsync(
                () => Task.FromResult(Volatile.Read(ref attempts) >= 3), "the message must come back");
            (await worker.IsReadyAsync()).Should().BeTrue("a refusal does not end the subscription");
            await channel.QueueDeleteAsync(destination, cancellationToken: Cancellation);
        }

        // Nobody creates the queue again but the worker, by itself.
        var failed = await environment.WaitForFailedAsync();
        Encoding.UTF8.GetString(failed.Body.Span).Should().Be(body);
        failed.BasicProperties.Headers!["orderflow-attempt"].Should().Be(policy.MaxAttempts);
        attempts.Should().BeGreaterThan(policy.MaxAttempts, "the message came back at least once");
        worker.Proxy.Accepted.Should().Be(connections, "the connection was never lost");
        await Eventually.TrueAsync(worker.IsReadyAsync, "the worker must be consuming again");
    }

    [Fact]
    public async Task Broker_gives_up_a_message_that_keeps_bringing_the_worker_down()
    {
        const int Limit = 20;
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await (await environment.StartWorkerAsync()).DisposeAsync();
        await environment.PublishAsync("poison", new BasicProperties { MessageId = "poison id" });

        // Returning the message on purpose does not count.
        var channel = await environment.GetChannelAsync();
        for (var i = 0; i < Limit + 5; i++)
        {
            var delivery = await TakeUnacknowledgedAsync(channel, ProcessingEnvironment.ProcessingQueue);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, Cancellation);
        }

        for (var i = 0; i <= Limit; i++)
        {
            (await environment.GetFailedAsync()).Should().BeNull();
            await InterruptDeliveryAsync(environment, ProcessingEnvironment.ProcessingQueue);
        }

        var failed = await environment.WaitForFailedAsync();
        failed.BasicProperties.MessageId.Should().Be("poison id");
        Encoding.UTF8.GetString(failed.Body.Span).Should().Be("poison");
    }

    [Fact]
    public async Task Failed_queue_never_gives_up_a_message()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync();
        await environment.PublishAsync("not json", new BasicProperties { MessageId = "original id" });

        // Someone who reads the queue and loses the connection more often than the broker's own limit of 20.
        for (var i = 0; i < 25; i++)
        {
            await InterruptDeliveryAsync(environment, ProcessingEnvironment.FailedQueue);
        }

        (await environment.WaitForFailedAsync()).BasicProperties.MessageId.Should().Be("original id");
    }

    /// <summary>Receives the next message and loses the connection before acknowledging it.</summary>
    private static async Task InterruptDeliveryAsync(ProcessingEnvironment environment, string queue)
    {
        using var proxy = new TcpProxy(environment.BrokerPort);
        await using var connection = await environment.OpenConnectionAsync(proxy.Port);
        await TakeUnacknowledgedAsync(await connection.CreateChannelAsync(cancellationToken: Cancellation), queue);
        proxy.Cut();
    }

    private static async Task<BasicGetResult> TakeUnacknowledgedAsync(IChannel channel, string queue)
    {
        BasicGetResult? delivery = null;
        await Eventually.TrueAsync(
            async () => (delivery = await channel.BasicGetAsync(queue, autoAck: false, Cancellation)) is not null,
            "the message must be in the queue");

        return delivery!;
    }

    // Texts arrive as bytes.
    private static string TextOf(object? header) =>
        header is byte[] bytes ? Encoding.UTF8.GetString(bytes) : $"{header}";
}
