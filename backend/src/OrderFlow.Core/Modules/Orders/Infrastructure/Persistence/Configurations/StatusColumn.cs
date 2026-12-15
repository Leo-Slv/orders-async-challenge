using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Configurations;

/// <summary>How the two tables that have a status store it: as text, readable without the code.</summary>
internal static class StatusColumn
{
    public const string Check = "status IN ('Pending', 'Processing', 'Completed')";

    public static PropertyBuilder<OrderStatus> IsStatus(this PropertyBuilder<OrderStatus> property) =>
        property.HasConversion<string>().HasMaxLength(20);
}
