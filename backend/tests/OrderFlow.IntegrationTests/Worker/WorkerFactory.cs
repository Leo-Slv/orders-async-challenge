using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Worker;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>The real Worker host, in the environment the containers use.</summary>
internal sealed class WorkerFactory(
    int postgresPort,
    int rabbitMqPort,
    params (string Name, string Value)[] overrides) : WebApplicationFactory<WorkerMarker>
{
    public const string Username = "someone";
    public const string Password = "not-a-secret";

    /// <summary>Replaces services of the host, such as the clock.</summary>
    public Action<IServiceCollection>? ReplaceServices { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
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
