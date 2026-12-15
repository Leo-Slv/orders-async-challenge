using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging;

namespace OrderFlow.UnitTests.Messaging;

public sealed class RabbitMqSettingsTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("65535")]
    public void Complete_settings_are_accepted(string port)
    {
        var register = () => Register("Port", port);

        register.Should().NotThrow();
    }

    [Theory]
    [InlineData("Host", null)]
    [InlineData("Host", " ")]
    [InlineData("Port", null)]
    [InlineData("Username", "")]
    [InlineData("Password", "")]
    public void Missing_setting_is_named(string name, string? value)
    {
        var register = () => Register(name, value);

        register.Should().Throw<InvalidOperationException>()
            .WithMessage($"RabbitMq:{name} is missing. Set the RabbitMq__{name} environment variable.");
    }

    [Theory]
    [InlineData("misplaced-secret")]
    [InlineData("0")]
    [InlineData("-5672")]
    [InlineData("65536")]
    public void Invalid_port_is_rejected_without_repeating_the_value(string port)
    {
        var register = () => Register("Port", port);

        var exception = register.Should().Throw<InvalidOperationException>().Which;
        exception.Message.Should().Be(
            "RabbitMq:Port must be a number between 1 and 65535. Set the RabbitMq__Port environment variable.");
        exception.InnerException.Should().BeNull();
    }

    private static void Register(string name, string? value)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RabbitMq:Host"] = "broker",
            ["RabbitMq:Port"] = "5672",
            ["RabbitMq:Username"] = "someone",
            ["RabbitMq:Password"] = "not-a-secret",
            [$"RabbitMq:{name}"] = value,
        };

        new ServiceCollection().AddMessagingModule(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }
}
