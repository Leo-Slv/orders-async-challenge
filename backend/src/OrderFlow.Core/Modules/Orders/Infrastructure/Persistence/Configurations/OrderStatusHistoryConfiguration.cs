using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistoryPersistenceModel>
{
    public const string PrimaryKey = "pk_order_status_history";

    public void Configure(EntityTypeBuilder<OrderStatusHistoryPersistenceModel> builder)
    {
        builder.ToTable("order_status_history", table =>
            table.HasCheckConstraint("ck_order_status_history_status", StatusColumn.Check));

        // Also keeps a status from being recorded twice, and serves the search by order.
        builder.HasKey(change => new { change.OrderId, change.Status }).HasName(PrimaryKey);
        builder.Property(change => change.OrderId).HasColumnName("order_id").ValueGeneratedNever();
        builder.Property(change => change.Status).HasColumnName("status").IsStatus().ValueGeneratedNever();
        builder.Property(change => change.OccurredAt).HasColumnName("occurred_at");
    }
}
