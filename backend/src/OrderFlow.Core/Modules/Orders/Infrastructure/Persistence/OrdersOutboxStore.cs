using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

/// <summary>Each method runs a single statement, which PostgreSQL commits by itself.</summary>
internal sealed class OrdersOutboxStore(OrdersDbContext context) : IOutboxStore
{
    public async Task<OutboxClaim> ClaimAsync(int batchSize, TimeSpan lease, CancellationToken cancellationToken)
    {
        var claimId = Guid.NewGuid();

        // As a subquery of WHERE, the search could run more than once and exceed the limit. A CTE that
        // locks rows runs only once.
        var messages = await context.OutboxMessages
            .FromSql(
                $"""
                WITH batch AS (
                    SELECT id
                    FROM orders.outbox_messages
                    WHERE published_at IS NULL AND (locked_until IS NULL OR locked_until <= now())
                    ORDER BY occurred_at, id
                    LIMIT {batchSize}
                    FOR UPDATE SKIP LOCKED
                )
                UPDATE orders.outbox_messages AS message
                SET claim_id = {claimId},
                    locked_until = now() + {lease},
                    publish_attempts = message.publish_attempts + 1
                FROM batch
                WHERE message.id = batch.id
                RETURNING message.*
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // RETURNING does not guarantee any order.
        return new OutboxClaim(
            claimId,
            [.. messages.OrderBy(message => message.OccurredAt).ThenBy(message => message.Id)]);
    }

    public async Task<bool> MarkPublishedAsync(Guid messageId, Guid claimId, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE orders.outbox_messages
            SET published_at = now(), claim_id = NULL, locked_until = NULL
            WHERE id = {messageId} AND claim_id = {claimId}
            """,
            cancellationToken) == 1;

    public async Task<bool> ReleaseAsync(
        Guid messageId,
        Guid claimId,
        TimeSpan pause,
        CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE orders.outbox_messages
            SET claim_id = NULL, locked_until = now() + {pause}
            WHERE id = {messageId} AND claim_id = {claimId}
            """,
            cancellationToken) == 1;
}
