using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <param name="Concurrency">How many messages one instance receives and processes at the same time.</param>
internal sealed record ConsumerOptions(ushort Concurrency)
{
    private const string Setting = "Messaging:ConsumerConcurrency";
    private const int Minimum = 2;
    private const int Maximum = 1000;

    public static ConsumerOptions Read(IConfiguration configuration) =>
        ushort.TryParse(configuration[Setting], NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value is >= Minimum and <= Maximum
                ? new ConsumerOptions(value)
                : throw new InvalidOperationException(
                    $"{Setting} must be a number between {Minimum} and {Maximum}. "
                    + "Set the Messaging__ConsumerConcurrency environment variable.");
}
