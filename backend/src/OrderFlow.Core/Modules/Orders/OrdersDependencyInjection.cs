using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts;
using OrderFlow.Core.Modules.Orders.Infrastructure;
using OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;
using OrderFlow.Core.Shared.Postgres;

namespace OrderFlow.Core.Modules.Orders;

public static class OrdersDependencyInjection
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgres(configuration);
        services.AddDbContext<OrdersDbContext>((provider, options) =>
            options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()));
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IIdGenerator, UuidV7Generator>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IOrderQueries, OrderQueries>();
        services.AddScoped<IOrderAnalytics, OrderAnalytics>();
        services.AddScoped<IOutbox, OrdersOutbox>();
        services.AddScoped<IOutboxStore, OrdersOutboxStore>();
        services.AddScoped<IInbox, OrdersInbox>();
        services.AddScoped<IUnitOfWork, OrdersUnitOfWork>();

        services.AddScoped<CreateOrderUseCase>();
        services.AddScoped<ListOrdersUseCase>();
        services.AddScoped<GetOrderUseCase>();
        services.AddScoped<StartOrderProcessingUseCase>();
        services.AddScoped<CompleteOrderProcessingUseCase>();

        return services;
    }
}
