using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Orders.Domain;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<OrderPersistenceModel>
{
    public void Configure(EntityTypeBuilder<OrderPersistenceModel> builder)
    {
        builder.ToTable("orders", table =>
        {
            table.HasCheckConstraint("ck_orders_amount", "amount > 0");
            table.HasCheckConstraint("ck_orders_status", StatusColumn.Check);
        });

        builder.HasKey(order => order.Id).HasName("pk_orders");
        builder.Property(order => order.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(order => order.Customer).HasColumnName("customer").HasMaxLength(Order.MaxTextLength);
        builder.Property(order => order.Product).HasColumnName("product").HasMaxLength(Order.MaxTextLength);
        builder.Property(order => order.Amount).HasColumnName("amount").HasPrecision(18, Order.AmountDecimals);
        builder.Property(order => order.Status).HasColumnName("status").IsStatus();
        builder.Property(order => order.CreatedAt).HasColumnName("created_at");
        builder.Property(order => order.Version).HasColumnName("version").IsConcurrencyToken();

        builder.HasMany(order => order.History)
            .WithOne()
            .HasForeignKey(change => change.OrderId)
            .HasConstraintName("fk_order_status_history_orders");
    }
}
