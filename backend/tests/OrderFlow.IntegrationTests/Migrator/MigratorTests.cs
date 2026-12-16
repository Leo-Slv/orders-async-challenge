using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OrderFlow.IntegrationTests.Migrator;

public sealed class MigratorTests
{
    private const string Password = "never-in-the-logs";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrates_an_empty_database_once()
    {
        await using var postgres = new PostgreSqlBuilder(TestImages.Postgres).WithPassword(Password).Build();
        await postgres.StartAsync(Cancellation);
        await using var dataSource = NpgsqlDataSource.Create(postgres.GetConnectionString());
        var schemaCount = dataSource.CreateCommand(
            $"SELECT count(*) FROM information_schema.schemata WHERE schema_name = '{OrdersDbContext.Schema}'");
        (await schemaCount.ExecuteScalarAsync(Cancellation)).Should().Be(0L);

        var first = await MigratorProcess.RunAsync(postgres.GetConnectionString(), Cancellation);
        var second = await MigratorProcess.RunAsync(postgres.GetConnectionString(), Cancellation);

        first.ExitCode.Should().Be(0, first.Output);
        second.ExitCode.Should().Be(0, second.Output);
        (first.Output + second.Output).Should().NotContain(Password).And.NotContain("fail:");
        (await schemaCount.ExecuteScalarAsync(Cancellation)).Should().Be(1L);

        await using var context = CreateContext(postgres.GetConnectionString());
        var applied = await context.Database.GetAppliedMigrationsAsync(Cancellation);
        applied.Should().SatisfyRespectively(
            migration => migration.Should().EndWith("_CreateOrdersSchema"),
            migration => migration.Should().EndWith("_AddOrders"),
            migration => migration.Should().EndWith("_AddMessageDelivery"),
            migration => migration.Should().EndWith("_AddOutboxTraceContext"));
    }

    [Fact]
    public async Task Fails_when_the_database_is_unreachable()
    {
        var result = await MigratorProcess.RunAsync(
            $"Host=127.0.0.1;Port=1;Database=orderflow;Username=someone;Password={Password}",
            Cancellation);

        result.ExitCode.Should().Be(1);
        result.Output.Should().Contain("Migration failed: Failed to connect to 127.0.0.1:1")
            .And.NotContain(Password);
    }

    [Fact]
    public async Task Fails_naming_the_missing_setting()
    {
        var result = await MigratorProcess.RunAsync(connectionString: "", Cancellation);

        result.ExitCode.Should().Be(1);
        result.Output.Should().Contain("Migration failed: ConnectionStrings:OrderFlow is missing.");
    }

    [Fact]
    public void Migrations_match_the_model()
    {
        using var context = CreateContext("Host=unused");

        context.Database.HasPendingModelChanges().Should().BeFalse();
    }

    private static OrdersDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql(connectionString).Options);
}
