using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OrderFlow.Core.Modules.Auth.Application;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;
using OrderFlow.Core.Shared.Postgres;

namespace OrderFlow.Core.Modules.Auth;

public static class AuthDependencyInjection
{
    /// <summary>Requires an <see cref="IPasswordHasher"/> and an <see cref="ILoginLimit"/>.</summary>
    public static IServiceCollection AddAuthModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthDatabase(configuration);
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IAuthUnitOfWork, AuthUnitOfWork>();

        services.AddScoped<RegisterUserUseCase>();
        services.AddScoped<LoginUseCase>();
        services.AddScoped<RenewSessionUseCase>();
        services.AddScoped<LogoutUseCase>();

        return services;
    }

    /// <summary>Only the tables, for who applies the migrations.</summary>
    public static IServiceCollection AddAuthDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPostgres(configuration);

        return services.AddDbContext<AuthDbContext>((provider, options) => options.UseNpgsql(
            provider.GetRequiredService<NpgsqlDataSource>(), AuthDbContext.KeepOwnHistory));
    }
}
