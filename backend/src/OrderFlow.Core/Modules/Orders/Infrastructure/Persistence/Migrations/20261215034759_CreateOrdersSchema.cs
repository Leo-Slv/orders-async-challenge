using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateOrdersSchema : Migration
    {
        // Written by hand: EF Core only generates the schema together with its first table.

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropSchema(name: "orders");
        }
    }
}
