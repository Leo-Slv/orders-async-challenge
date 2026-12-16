using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderFlow.Core.Modules.Auth;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;
using OrderFlow.Core.Modules.Orders;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddOrdersModule(builder.Configuration);
    builder.Services.AddAuthDatabase(builder.Configuration);

    // The host is never started: this process only needs its configuration, logging and services.
    using var host = builder.Build();
    await using var scope = host.Services.CreateAsyncScope();
    await MigrateAsync(scope.ServiceProvider.GetRequiredService<OrdersDbContext>());
    await MigrateAsync(scope.ServiceProvider.GetRequiredService<AuthDbContext>());

    Console.WriteLine("Database is up to date.");
    return 0;
}
// `dotnet ef` stops the program with HostAbortedException once the host is built.
catch (Exception exception) when (exception is not HostAbortedException)
{
    // Messages only: the failing SQL, when there is one, is already in EF Core's log. The inner ones
    // matter because EF Core wraps connection errors in a generic exception.
    for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
    {
        Console.Error.WriteLine($"Migration failed: {cause.Message}");
    }

    return 1;
}

static async Task MigrateAsync(DbContext context)
{
    // MigrateAsync reads this table before creating it, which logs a misleading error on an empty database.
    await context.Database.GetService<IHistoryRepository>().CreateIfNotExistsAsync();
    await context.Database.MigrateAsync();
}
