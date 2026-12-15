using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class OutboxStoreTests(PostgresServer postgres)
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Claims_the_oldest_messages_first_up_to_the_limit()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        // Stored out of order. The last two have the same instant.
        await AddMessageAsync(api, Id(4), Start.AddSeconds(2));
        await AddMessageAsync(api, Id(3), Start.AddSeconds(2));
        await AddMessageAsync(api, Id(1), Start.AddSeconds(1));
        await AddMessageAsync(api, Id(2), Start);

        IdsOf(await ClaimAsync(api, batchSize: 3)).Should().Equal(Id(2), Id(1), Id(3));
        IdsOf(await ClaimAsync(api, batchSize: 3)).Should().Equal(Id(4));
        IdsOf(await ClaimAsync(api, batchSize: 3)).Should().BeEmpty();
    }

    [Fact]
    public async Task Claimed_message_has_its_content_and_the_claim()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);

        var claim = await ClaimAsync(api);

        var message = claim.Messages.Should().ContainSingle().Subject;
        message.Id.Should().Be(Id(1));
        message.CorrelationId.Should().Be(Id(1));
        message.EventType.Should().Be("OrderCreated");
        message.Payload.Should().Be("""{"a": 1}""");
        message.OccurredAt.Should().Be(Start);
        message.PublishedAt.Should().BeNull();
        message.ClaimId.Should().Be(claim.ClaimId);
        message.PublishAttempts.Should().Be(1);
        // Read through another connection, so the claim is already committed.
        (await CountAsync(
            api,
            $"""
            claim_id = '{claim.ClaimId}' AND publish_attempts = 1
            AND locked_until BETWEEN now() + interval '30 s' AND now() + interval '60 s'
            """)).Should().Be(1);
    }

    [Fact]
    public async Task Simultaneous_claims_never_share_a_message()
    {
        const int Total = 300;
        const int BatchSize = 7;
        await using var api = await OrdersApi.StartAsync(postgres);
        await api.ExecuteAsync(
            $$"""
            INSERT INTO orders.outbox_messages (id, correlation_id, event_type, payload, occurred_at)
            SELECT gen_random_uuid(), gen_random_uuid(), 'OrderCreated', '{}', now() - n * interval '1 s'
            FROM generate_series(1, {{Total}}) AS n
            """);

        var claimed = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(ClaimEverythingAsync)));

        claimed.SelectMany(ids => ids).Should().HaveCount(Total).And.OnlyHaveUniqueItems();
        (await CountAsync(api, "publish_attempts = 1")).Should().Be(Total);

        async Task<List<Guid>> ClaimEverythingAsync()
        {
            var ids = new List<Guid>();
            while (true)
            {
                var claim = await ClaimAsync(api, BatchSize);
                claim.Messages.Count.Should().BeLessThanOrEqualTo(BatchSize);
                if (claim.Messages.Count == 0)
                {
                    return ids;
                }

                ids.AddRange(IdsOf(claim));
            }
        }
    }

    [Fact]
    public async Task Message_being_claimed_by_another_instance_is_skipped_without_waiting()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);
        await AddMessageAsync(api, Id(2), Start.AddSeconds(1));
        await using var connection = await api.Database.OpenConnectionAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT id FROM orders.outbox_messages WHERE id = '{Id(1)}' FOR UPDATE";
        await command.ExecuteScalarAsync(Cancellation);

        var claim = await ClaimAsync(api, batchSize: 1).WaitAsync(TimeSpan.FromSeconds(10), Cancellation);

        IdsOf(claim).Should().Equal(Id(2));
    }

    [Fact]
    public async Task Expired_claim_is_taken_over_and_loses_its_rights()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);
        var lost = await ClaimAsync(api);
        IdsOf(await ClaimAsync(api)).Should().BeEmpty("the lease is still valid");

        await ExpireLocksAsync(api);
        var current = await ClaimAsync(api);

        current.ClaimId.Should().NotBe(lost.ClaimId);
        current.Messages.Should().ContainSingle().Which.PublishAttempts.Should().Be(2);
        (await MarkPublishedAsync(api, lost)).Should().BeFalse();
        (await ReleaseAsync(api, lost, TimeSpan.Zero)).Should().BeFalse();
        (await CountAsync(
            api,
            $"claim_id = '{current.ClaimId}' AND published_at IS NULL AND locked_until > now()")).Should().Be(1);
        (await MarkPublishedAsync(api, current)).Should().BeTrue();
    }

    [Fact]
    public async Task Expired_claim_that_nobody_took_over_can_still_mark_the_message()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);
        var claim = await ClaimAsync(api);
        await ExpireLocksAsync(api);

        (await MarkPublishedAsync(api, claim)).Should().BeTrue();
    }

    [Fact]
    public async Task Published_message_is_never_claimed_again()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);
        await AddMessageAsync(api, Id(2), Start.AddSeconds(1));
        var claim = await ClaimAsync(api, batchSize: 1);

        (await MarkPublishedAsync(api, claim)).Should().BeTrue();

        (await CountAsync(
            api,
            $"""
            id = '{Id(1)}' AND claim_id IS NULL AND locked_until IS NULL
            AND published_at BETWEEN now() - interval '30 s' AND now()
            """)).Should().Be(1);
        (await MarkPublishedAsync(api, claim)).Should().BeFalse();
        (await ReleaseAsync(api, claim, TimeSpan.Zero)).Should().BeFalse();
        IdsOf(await ClaimAsync(api)).Should().Equal(Id(2));
    }

    [Fact]
    public async Task Released_message_waits_for_the_pause_without_holding_the_others()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await AddMessageAsync(api, Id(1), Start);
        var claim = await ClaimAsync(api);

        (await ReleaseAsync(api, claim, pause: OneMinute * 2)).Should().BeTrue();

        (await CountAsync(
            api,
            """
            claim_id IS NULL AND published_at IS NULL
            AND locked_until BETWEEN now() + interval '90 s' AND now() + interval '120 s'
            """)).Should().Be(1);
        (await MarkPublishedAsync(api, claim)).Should().BeFalse("the claim has ended");
        await AddMessageAsync(api, Id(2), Start.AddSeconds(1));
        IdsOf(await ClaimAsync(api)).Should().Equal(Id(2));

        await ExpireLocksAsync(api);
        IdsOf(await ClaimAsync(api)).Should().Equal(Id(1), Id(2));
    }

    private static Guid Id(int position) => Guid.Parse($"0193c8f2-7a1e-7c3b-9d54-{position:d12}");

    private static IEnumerable<Guid> IdsOf(OutboxClaim claim) => claim.Messages.Select(message => message.Id);

    private static Task AddMessageAsync(OrdersApi api, Guid id, DateTimeOffset occurredAt) => api.ExecuteAsync(
        $$"""
        INSERT INTO orders.outbox_messages (id, correlation_id, event_type, payload, occurred_at)
        VALUES ('{{id}}', '{{id}}', 'OrderCreated', '{"a": 1}', '{{occurredAt:O}}')
        """);

    /// <summary>Replaces the wait for the end of a lease or of a pause.</summary>
    private static Task ExpireLocksAsync(OrdersApi api) =>
        api.ExecuteAsync("UPDATE orders.outbox_messages SET locked_until = now() - interval '1 s'");

    private static async Task<long> CountAsync(OrdersApi api, string condition)
    {
        await using var command = api.Database.CreateCommand(
            $"SELECT count(*) FROM orders.outbox_messages WHERE {condition}");
        return (long)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    private static Task<OutboxClaim> ClaimAsync(OrdersApi api, int batchSize = 50) =>
        UseStoreAsync(api, store => store.ClaimAsync(batchSize, lease: OneMinute, Cancellation));

    private static Task<bool> MarkPublishedAsync(OrdersApi api, OutboxClaim claim) =>
        UseStoreAsync(api, store => store.MarkPublishedAsync(claim.Messages[0].Id, claim.ClaimId, Cancellation));

    private static Task<bool> ReleaseAsync(OrdersApi api, OutboxClaim claim, TimeSpan pause) =>
        UseStoreAsync(api, store => store.ReleaseAsync(claim.Messages[0].Id, claim.ClaimId, pause, Cancellation));

    /// <summary>Each call has its own scope and connection, as another instance would.</summary>
    private static async Task<T> UseStoreAsync<T>(OrdersApi api, Func<IOutboxStore, Task<T>> use)
    {
        await using var scope = api.CreateScope();
        return await use(scope.ServiceProvider.GetRequiredService<IOutboxStore>());
    }
}
