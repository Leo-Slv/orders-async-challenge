using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Core.Modules.Messaging;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Messaging;

public sealed class RabbitMqHealthCheckTests
{
    private const string Username = "someone";
    private const string Password = "not-a-secret";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HealthStatus.Degraded)]
    [InlineData(HealthStatus.Unhealthy)]
    public async Task Broker_that_refuses_connections_has_the_status_chosen_by_the_executable(HealthStatus status)
    {
        await using var services = CreateServices(FreePort.Find(), status);

        (await CheckAsync(services)).Should().Be(status);
    }

    [Fact]
    public async Task Broker_that_never_answers_fails_in_time()
    {
        using var server = new SilentServer();
        await using var services = CreateServices(server.Port, HealthStatus.Degraded);

        // The second check joins the attempt that the first one left behind.
        for (var i = 0; i < 2; i++)
        {
            var elapsed = Stopwatch.StartNew();
            (await CheckAsync(services)).Should().Be(HealthStatus.Degraded);
            elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task Checks_share_one_connection_and_leave_no_channel_open()
    {
        await using var broker = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithUsername(Username)
            .WithPassword(Password)
            .Build();
        await broker.StartAsync(Cancellation);
        await using var services = CreateServices(
            broker.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort),
            HealthStatus.Unhealthy);

        var statuses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => CheckAsync(services)));

        statuses.Should().AllBeEquivalentTo(HealthStatus.Healthy);
        (await ListAsync(broker, "list_connections", "pid")).Should().ContainSingle();
        (await ListAsync(broker, "list_channels", "pid")).Should().BeEmpty();
    }

    private static ServiceProvider CreateServices(int port, HealthStatus failureStatus)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RabbitMq:Host"] = "127.0.0.1",
            ["RabbitMq:Port"] = port.ToString(),
            ["RabbitMq:Username"] = Username,
            ["RabbitMq:Password"] = Password,
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMessagingModule(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddHealthChecks().AddRabbitMqHealthCheck(failureStatus);

        return services.BuildServiceProvider();
    }

    private static async Task<HealthStatus> CheckAsync(IServiceProvider services)
    {
        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Cancellation);
        return report.Entries.Should().ContainKey("rabbitmq").WhoseValue.Status;
    }

    private static async Task<string[]> ListAsync(RabbitMqContainer broker, params string[] command)
    {
        var result = await broker.ExecAsync(["rabbitmqctl", "-q", "--no-table-headers", .. command], Cancellation);
        result.ExitCode.Should().Be(0, result.Stderr);
        return result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
