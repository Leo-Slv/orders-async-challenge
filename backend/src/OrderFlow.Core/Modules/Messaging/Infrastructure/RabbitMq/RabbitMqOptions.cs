using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

internal sealed record RabbitMqOptions(
    string Host,
    int Port,
    string VirtualHost,
    string Username,
    string Password)
{
    private const string Section = "RabbitMq";

    /// <summary>
    /// Reads the settings and fails with a message that names the invalid one, never its value.
    /// The configuration binder is not used because its conversion errors quote the value.
    /// </summary>
    public static RabbitMqOptions Read(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);

        return new RabbitMqOptions(
            ReadRequired(section, nameof(Host)),
            ReadPort(section),
            ReadVirtualHost(section),
            ReadRequired(section, nameof(Username)),
            ReadRequired(section, nameof(Password)));
    }

    private static int ReadPort(IConfigurationSection section)
    {
        var value = ReadRequired(section, nameof(Port));

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port is >= 1 and <= 65535
                ? port
                : throw Invalid(nameof(Port), "must be a number between 1 and 65535");
    }

    // Optional: "/" is the one every broker starts with.
    private static string ReadVirtualHost(IConfigurationSection section) =>
        section[nameof(VirtualHost)] is { Length: > 0 } value ? value : "/";

    private static string ReadRequired(IConfigurationSection section, string name)
    {
        var value = section[name];

        return string.IsNullOrWhiteSpace(value) ? throw Invalid(name, "is missing") : value;
    }

    private static InvalidOperationException Invalid(string name, string problem) =>
        new($"{Section}:{name} {problem}. Set the {Section}__{name} environment variable.");
}
