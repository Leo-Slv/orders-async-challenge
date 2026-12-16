using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using OrderFlow.Api.Modules.Orders.Presentation.Realtime;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;

namespace OrderFlow.Api.Modules.Auth.Infrastructure;

/// <summary>Who may call the protected endpoints, and what the Auth module needs from this executable.</summary>
internal static class TokenAuthentication
{
    /// <summary>The name that the SignalR client uses.</summary>
    private const string QueryParameter = "access_token";

    /// <summary>Requires the clock that the modules register.</summary>
    public static IServiceCollection AddTokenAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Read here, and not when the first token arrives, so that an invalid value prevents the startup.
        var settings = JwtSettings.Read(configuration);

        services.AddSingleton(provider =>
            new AccessTokenIssuer(settings, provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ILoginLimit, LoginLimit>();

        services.AddAuthorization();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<TimeProvider>((options, clock) => Configure(options, settings, clock));

        return services;
    }

    private static void Configure(JwtBearerOptions options, JwtSettings settings, TimeProvider clock)
    {
        options.MapInboundClaims = false;
        // The reason of the refusal would go to the WWW-Authenticate header.
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = JwtSettings.Issuer,
            ValidAudience = JwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(settings.SigningKey),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            // The default tolerates 5 minutes and always uses the clock of the system.
            LifetimeValidator = (notBefore, expires, _, _) =>
                clock.GetUtcNow().UtcDateTime is var now && notBefore <= now && now < expires,
        };
        options.Events = new JwtBearerEvents { OnMessageReceived = ReadFromQuery };
    }

    /// <summary>
    /// The browser cannot send headers when it opens a WebSocket. Anywhere else the query is ignored, because
    /// addresses end up in histories and logs.
    /// </summary>
    private static Task ReadFromQuery(MessageReceivedContext context)
    {
        if (context.Request.Path.StartsWithSegments(OrderRealtime.Path)
            && context.Request.Headers.Authorization.Count == 0)
        {
            context.Token = context.Request.Query[QueryParameter];
        }

        return Task.CompletedTask;
    }
}
