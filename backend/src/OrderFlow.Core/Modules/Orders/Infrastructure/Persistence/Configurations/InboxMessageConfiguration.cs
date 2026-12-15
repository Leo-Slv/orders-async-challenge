using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public const string PrimaryKey = "pk_inbox_messages";

    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");

        // Also keeps two simultaneous deliveries from completing the same message.
        builder.HasKey(message => new { message.Consumer, message.MessageId }).HasName(PrimaryKey);
        builder.Property(message => message.Consumer).HasColumnName("consumer").HasMaxLength(100);
        builder.Property(message => message.MessageId).HasColumnName("message_id").ValueGeneratedNever();
        builder.Property(message => message.ProcessedAt).HasColumnName("processed_at");
    }
}
