using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id).HasName("pk_outbox_messages");
        builder.Property(message => message.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(message => message.CorrelationId).HasColumnName("correlation_id");
        builder.Property(message => message.EventType).HasColumnName("event_type").HasMaxLength(100);
        builder.Property(message => message.Payload).HasColumnName("payload").HasColumnType("jsonb");
        builder.Property(message => message.OccurredAt).HasColumnName("occurred_at");
        builder.Property(message => message.TraceParent).HasColumnName("trace_parent").HasMaxLength(55);
        builder.Property(message => message.PublishedAt).HasColumnName("published_at");
        builder.Property(message => message.ClaimId).HasColumnName("claim_id");
        builder.Property(message => message.LockedUntil).HasColumnName("locked_until");
        builder.Property(message => message.PublishAttempts).HasColumnName("publish_attempts").HasDefaultValue(0);

        // Serves the relay's search. It stays small because published messages leave it.
        builder.HasIndex(message => new { message.OccurredAt, message.Id })
            .HasDatabaseName("ix_outbox_messages_pending")
            .HasFilter("published_at IS NULL");
    }
}
