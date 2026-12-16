using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Api;
using OrderFlow.IntegrationTests.Auth;

namespace OrderFlow.IntegrationTests.Api;

/// <summary>
/// The real API host, in the environment the containers use. Its clients are already authenticated, except
/// those of <see cref="CreateAnonymousClient"/>.
/// </summary>
internal sealed class ApiFactory(
    int postgresPort,
    int rabbitMqPort,
    params (string Name, string Value)[] overrides) : WebApplicationFactory<ApiMarker>
{
    public const string Username = "someone";
    public const string Password = "not-a-secret";

    /// <summary>Replaces services of the host, such as the clock.</summary>
    public Action<IServiceCollection>? ReplaceServices { get; init; }

    /// <summary>Sends no token, unless the test adds one.</summary>
    public HttpClient CreateAnonymousClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        return client;
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Valid);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("Jwt:SigningKey", TestTokens.SigningKey);
        builder.UseSetting("Jwt:LifetimeMinutes", "15");
        builder.UseSetting(
            "ConnectionStrings:OrderFlow",
            $"Host=127.0.0.1;Port={postgresPort};Database=orderflow;Username={Username};Password={Password}");
        builder.UseSetting("RabbitMq:Host", "127.0.0.1");
        builder.UseSetting("RabbitMq:Port", rabbitMqPort.ToString());
        builder.UseSetting("RabbitMq:Username", Username);
        builder.UseSetting("RabbitMq:Password", Password);

        foreach (var (name, value) in overrides)
        {
            builder.UseSetting(name, value);
        }

        if (ReplaceServices is not null)
        {
            builder.ConfigureTestServices(ReplaceServices);
        }
    }
}
