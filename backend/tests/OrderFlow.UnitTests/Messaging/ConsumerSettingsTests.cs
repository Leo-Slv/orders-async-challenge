using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging;

namespace OrderFlow.UnitTests.Messaging;

public sealed class ConsumerSettingsTests
{
    [Theory]
    [InlineData("2")]
    [InlineData("1000")]
    public void Concurrency_within_the_limits_is_accepted(string value)
    {
        var register = () => Register(value);

        register.Should().NotThrow();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1001")]
    [InlineData("-20")]
    [InlineData("many")]
    public void Invalid_concurrency_is_rejected(string? value)
    {
        var register = () => Register(value);

        register.Should().Throw<InvalidOperationException>().WithMessage(
            "Messaging:ConsumerConcurrency must be a number between 2 and 1000. "
            + "Set the Messaging__ConsumerConcurrency environment variable.");
    }

    private static void Register(string? value) => new ServiceCollection().AddMessageConsumer(
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("Messaging:ConsumerConcurrency", value)])
            .Build());
}
