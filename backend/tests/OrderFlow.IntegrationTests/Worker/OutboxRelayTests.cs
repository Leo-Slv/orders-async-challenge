using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using RabbitMQ.Client;

namespace OrderFlow.IntegrationTests.Worker;

public sealed class OutboxRelayTests(PostgresServer postgres, RabbitMqServer broker)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static readonly Guid FixedOrderId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-000000000001");

    private static readonly DateTimeOffset FixedInstant =
        new DateTimeOffset(2026, 12, 15, 13, 45, 30, TimeSpan.Zero).AddMicroseconds(123_456);

    [Fact]
    public Task Order_created_is_published_in_the_agreed_format() => AssertPublishedFormatAsync(
        new OrderCreated(Guid.Parse("0193c8f2-7a1e-7c3b-9d54-000000000002"), FixedOrderId, FixedInstant),
        ProcessingEnvironment.RoutingKey,
        golden: "Order_created_envelope");

    [Fact]
    public Task Order_status_changed_is_published_in_the_agreed_format() => AssertPublishedFormatAsync(
        new OrderStatusChanged(
            Guid.Parse("0193c8f2-7a1e-7c3b-9d54-000000000003"),
            FixedOrderId,
            Status: "Processing",
            Version: 2,
            FixedInstant),
        "orders.order-status-changed",
        golden: "Order_status_changed_envelope");

    private async Task AssertPublishedFormatAsync(IntegrationEvent integrationEvent, string routingKey, string golden)
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var tap = await environment.TapEventsAsync();
        await using (var context = PostgresServer.CreateContext(environment.ConnectionString))
        {
            context.Add(OutboxMessage.From(integrationEvent));
            await context.SaveChangesAsync(Cancellation);
        }

        await environment.StartWorkerAsync();

        var published = await TakeAsync(environment, tap);
        await Golden.MatchAsync(Encoding.UTF8.GetString(published.Body.Span), golden);
        published.RoutingKey.Should().Be(routingKey);
        published.BasicProperties.MessageId.Should().Be(integrationEvent.MessageId.ToString());
        published.BasicProperties.CorrelationId.Should().Be(FixedOrderId.ToString());
        published.BasicProperties.Type.Should().Be(integrationEvent.EventType);
        published.BasicProperties.ContentType.Should().Be("application/json");
        published.BasicProperties.Persistent.Should().BeTrue();
    }

    [Fact]
    public async Task Message_that_reaches_no_queue_stays_pending()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync();
        var channel = await environment.GetChannelAsync();
        await channel.QueueUnbindAsync(
            ProcessingEnvironment.ProcessingQueue,
            ProcessingEnvironment.Exchange,
            ProcessingEnvironment.RoutingKey,
            cancellationToken: Cancellation);

        var orderId = await environment.CreateOrderAsync();

        await AssertNotPublishedAsync(environment, orderId);
        await channel.QueueBindAsync(
            ProcessingEnvironment.ProcessingQueue,
            ProcessingEnvironment.Exchange,
            ProcessingEnvironment.RoutingKey,
            cancellationToken: Cancellation);
        await environment.AssertProcessedOnceAsync(orderId);
        await AssertPublishedAsync(environment, orderId);
    }

    [Fact]
    public async Task Message_refused_by_a_queue_stays_pending()
    {
        const string Full = "full";
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync();
        var channel = await environment.GetChannelAsync();
        await channel.QueueDeclareAsync(
            Full,
            durable: true,
            exclusive: false,
            autoDelete: false,
            new Dictionary<string, object?> { ["x-max-length"] = 0, ["x-overflow"] = "reject-publish" },
            cancellationToken: Cancellation);
        await channel.QueueBindAsync(Full, ProcessingEnvironment.Exchange, "#", cancellationToken: Cancellation);

        var orderId = await environment.CreateOrderAsync();

        // The other queue may have accepted it, and then the consumer absorbs the repetitions.
        await AssertNotPublishedAsync(environment, orderId);
        await channel.QueueDeleteAsync(Full, cancellationToken: Cancellation);
        await AssertPublishedAsync(environment, orderId);
        await environment.AssertProcessedOnceAsync(orderId);
        await WaitForPendingAsync(environment, 0);
    }

    [Fact]
    public async Task Message_without_a_route_does_not_stop_the_others()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        // The oldest one, so it is always the first of the batch.
        await environment.ScalarAsync(
            """
            INSERT INTO orders.outbox_messages (id, correlation_id, event_type, payload, occurred_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Unknown', '{}', now() - interval '1 day')
            """);
        await environment.StartWorkerAsync();

        await environment.AssertProcessedOnceAsync(await environment.CreateOrderAsync());

        (await environment.CountAsync("orders.outbox_messages", "event_type = 'Unknown' AND published_at IS NULL"))
            .Should().Be(1);
    }

    [Fact]
    public async Task Crash_between_the_confirmation_and_the_mark_publishes_again_without_repeating_effects()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var tap = await environment.TapEventsAsync();
        var crashes = 1;
        await environment.StartWorkerAsync(
            ProcessingEnvironment.ShortDelays with { OutboxLease = TimeSpan.FromSeconds(1) },
            // As if the process ended right after the confirmation.
            replaceServices: InterceptStore(marking: _ =>
            {
                if (Interlocked.Decrement(ref crashes) >= 0)
                {
                    throw new InvalidOperationException("Crash.");
                }
            }));

        var orderId = await environment.CreateOrderAsync();

        await AssertPublishedAsync(environment, orderId);
        await environment.AssertProcessedOnceAsync(orderId);
        var messageId = (await environment.GetMessageIdAsync(orderId)).ToString();
        await WaitForPendingAsync(environment, 0);
        var published = new List<(string? Type, string? MessageId)>();
        while (await environment.TakeAsync(tap) is { } message)
        {
            published.Add((message.BasicProperties.Type, message.BasicProperties.MessageId));
        }

        published.Where(message => message.Type == "OrderCreated").Select(message => message.MessageId)
            .Should().Equal(messageId, messageId);
        published.Where(message => message.Type != "OrderCreated").Should()
            .HaveCount(2).And.OnlyHaveUniqueItems().And.OnlyContain(message => message.Type == "OrderStatusChanged");
    }

    [Fact]
    public async Task Two_relays_share_the_messages_and_take_over_an_abandoned_claim()
    {
        const int Total = 300;
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var tap = await environment.TapEventsAsync();
        // One of them was claimed by an instance that no longer exists, and its lease is still valid.
        await environment.ScalarAsync(
            $$"""
            INSERT INTO orders.outbox_messages
                (id, correlation_id, event_type, payload, occurred_at, claim_id, locked_until, publish_attempts)
            SELECT gen_random_uuid(), gen_random_uuid(), 'OrderCreated', '{}', now() - n * interval '1 s',
                   CASE WHEN n = 1 THEN gen_random_uuid() END,
                   CASE WHEN n = 1 THEN now() + interval '1 hour' END,
                   CASE WHEN n = 1 THEN 1 ELSE 0 END
            FROM generate_series(1, {{Total}}) AS n
            """);
        var abandoned = (Guid)(await environment.ScalarAsync(
            "SELECT id FROM orders.outbox_messages WHERE claim_id IS NOT NULL"))!;
        // Neither relay publishes its first batch before the other has one, so both hold claims at once.
        var waiting = 2;
        var bothClaimed = new TaskCompletionSource();
        var marked = new ConcurrentBag<(int Relay, string MessageId)>();
        await Task.WhenAll(StartRelayAsync(1), StartRelayAsync(2));
        await WaitForPendingAsync(environment, 1);

        // The end of the lease, without the wait.
        await environment.ScalarAsync(
            $"UPDATE orders.outbox_messages SET locked_until = now() WHERE id = '{abandoned}'");
        await WaitForPendingAsync(environment, 0);

        var published = new List<string>();
        while (await environment.TakeAsync(tap) is { } message)
        {
            published.Add(message.BasicProperties.MessageId!);
        }

        published.Should().HaveCount(Total).And.OnlyHaveUniqueItems();
        published[^1].Should().Be(abandoned.ToString(), "nobody could take it before the lease ended");
        (await environment.CountAsync("orders.outbox_messages", "publish_attempts = 1")).Should().Be(Total - 1);
        (await environment.CountAsync("orders.outbox_messages", $"id = '{abandoned}' AND publish_attempts = 2"))
            .Should().Be(1);
        marked.Select(mark => mark.MessageId).Should().BeEquivalentTo(published);
        marked.Select(mark => mark.Relay).Distinct().Should().HaveCount(2, "both relays must publish");

        Task<WorkerNode> StartRelayAsync(int relay)
        {
            var first = true;

            return environment.StartWorkerAsync(replaceServices: InterceptStore(
                claimed: async claim =>
                {
                    if (first && claim.Messages.Count > 0)
                    {
                        first = false;
                        if (Interlocked.Decrement(ref waiting) == 0)
                        {
                            bothClaimed.SetResult();
                        }

                        await bothClaimed.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
                    }
                },
                marking: messageId => marked.Add((relay, messageId.ToString()))));
        }
    }

    private static Task WaitForPendingAsync(ProcessingEnvironment environment, int count) => Eventually.TrueAsync(
        async () => await environment.CountAsync("orders.outbox_messages", "published_at IS NULL") == count,
        $"only {count} messages must be pending");

    private static async Task AssertNotPublishedAsync(ProcessingEnvironment environment, Guid orderId)
    {
        // Two attempts also prove that the message is tried again.
        await Eventually.TrueAsync(
            async () => await environment.CountAsync(
                "orders.outbox_messages",
                $"{ProcessingEnvironment.OrderCreatedOf(orderId)} AND publish_attempts >= 2") == 1,
            "the relay must try again");
        (await environment.CountAsync("orders.outbox_messages", "published_at IS NOT NULL")).Should().Be(0);
    }

    private static Task AssertPublishedAsync(ProcessingEnvironment environment, Guid orderId) =>
        Eventually.TrueAsync(
            async () => await environment.CountAsync(
                "orders.outbox_messages",
                $"{ProcessingEnvironment.OrderCreatedOf(orderId)} AND published_at IS NOT NULL") == 1,
            "the message must be marked as published");

    private static async Task<BasicGetResult> TakeAsync(ProcessingEnvironment environment, string queue)
    {
        BasicGetResult? message = null;
        await Eventually.TrueAsync(
            async () => (message = await environment.TakeAsync(queue)) is not null, "a message must arrive");

        return message!;
    }

    /// <summary>Runs code of the test around the calls of the relay to the real store.</summary>
    private static Action<IServiceCollection> InterceptStore(
        Func<OutboxClaim, Task>? claimed = null,
        Action<Guid>? marking = null) => services =>
        {
            var real = services.Single(service => service.ServiceType == typeof(IOutboxStore));
            services.AddScoped<IOutboxStore>(provider => new InterceptedStore(
                (IOutboxStore)ActivatorUtilities.CreateInstance(provider, real.ImplementationType!),
                claimed,
                marking));
        };

    private sealed class InterceptedStore(
        IOutboxStore real,
        Func<OutboxClaim, Task>? claimed,
        Action<Guid>? marking) : IOutboxStore
    {
        public async Task<OutboxClaim> ClaimAsync(
            int batchSize,
            TimeSpan lease,
            CancellationToken cancellationToken)
        {
            var claim = await real.ClaimAsync(batchSize, lease, cancellationToken);
            await (claimed?.Invoke(claim) ?? Task.CompletedTask);

            return claim;
        }

        public Task<bool> MarkPublishedAsync(Guid messageId, Guid claimId, CancellationToken cancellationToken)
        {
            marking?.Invoke(messageId);

            return real.MarkPublishedAsync(messageId, claimId, cancellationToken);
        }

        public Task<bool> ReleaseAsync(
            Guid messageId,
            Guid claimId,
            TimeSpan pause,
            CancellationToken cancellationToken) =>
            real.ReleaseAsync(messageId, claimId, pause, cancellationToken);
    }
}
