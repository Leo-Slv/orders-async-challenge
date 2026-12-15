using Microsoft.Extensions.Configuration;
using Npgsql;

namespace OrderFlow.Core.Shared.Postgres;

internal static class PostgresConnectionString
{
    private const string Name = "OrderFlow";

    /// <summary>
    /// Reads the connection string and fails with a message that names the setting,
    /// never its value, when it is missing or malformed.
    /// </summary>
    public static string Read(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(Name);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw Invalid("is missing");
        }

        NpgsqlConnectionStringBuilder parsed;
        try
        {
            parsed = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            // The original exception may quote part of the value, so it is not kept as inner exception.
            throw Invalid("is not a valid PostgreSQL connection string");
        }

        if (string.IsNullOrWhiteSpace(parsed.Host) || string.IsNullOrWhiteSpace(parsed.Database))
        {
            throw Invalid("must define Host and Database");
        }

        return connectionString;
    }

    private static InvalidOperationException Invalid(string problem) =>
        new($"ConnectionStrings:{Name} {problem}. Set the ConnectionStrings__{Name} environment variable.");
}
