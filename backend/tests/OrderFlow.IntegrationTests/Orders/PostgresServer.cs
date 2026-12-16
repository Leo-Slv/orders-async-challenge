using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;
using OrderFlow.IntegrationTests.Orders;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresServer))]

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>One server for all the tests of orders, where each one gets a database of its own.</summary>
public sealed class PostgresServer : IAsyncLifetime
{
    private const string Template = "migrated";

    // Without fsync, creating a database per test does not slow down the tests that run in parallel.
    // It only matters if the machine crashes: transactions work the same.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(TestImages.Postgres)
        .WithCommand("-c", "fsync=off")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsync($"CREATE DATABASE {Template}");

        // Without pooling, the connection closes at once: a database in use cannot be a template.
        await using var context = CreateContext(ConnectionStringOf(Template) + ";Pooling=false");
        await context.Database.MigrateAsync();
        await using var auth = CreateAuthContext(ConnectionStringOf(Template) + ";Pooling=false");
        await auth.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public Task<string> CreateMigratedDatabaseAsync() => CreateDatabaseAsync($"TEMPLATE {Template}");

    public Task<string> CreateEmptyDatabaseAsync() => CreateDatabaseAsync("");

    public static OrdersDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<OrdersDbContext>().UseNpgsql(connectionString).Options);

    public static AuthDbContext CreateAuthContext(string connectionString) => new(
        new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(connectionString, AuthDbContext.KeepOwnHistory).Options);

    private async Task<string> CreateDatabaseAsync(string options)
    {
        var name = $"test_{Guid.NewGuid():N}";
        await ExecuteAsync($"CREATE DATABASE {name} {options}");

        return ConnectionStringOf(name);
    }

    private string ConnectionStringOf(string database) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = database }.ConnectionString;

    private async Task ExecuteAsync(string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(_container.GetConnectionString());
        await using var command = dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}
