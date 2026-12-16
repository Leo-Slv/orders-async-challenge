using System.Globalization;
using System.Text;

namespace OrderFlow.Api.Modules.Auth.Infrastructure;

/// <param name="SigningKey">Secret: never goes to logs, traces or responses.</param>
/// <param name="Lifetime">For how long each access token is valid.</param>
internal sealed record JwtSettings(byte[] SigningKey, TimeSpan Lifetime)
{
    public const string Issuer = "orderflow-api";
    public const string Audience = "orderflow-web";

    // HMAC-SHA256 gains nothing from a longer key, and a shorter one weakens it.
    private const int MinKeyBytes = 32;
    private const int MaxLifetimeMinutes = 60;

    /// <exception cref="InvalidOperationException">A setting is missing or invalid. The message never has its value.</exception>
    public static JwtSettings Read(IConfiguration configuration)
    {
        var key = Encoding.UTF8.GetBytes(configuration["Jwt:SigningKey"] ?? "");
        if (key.Length < MinKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey must have at least {MinKeyBytes} bytes. Set the Jwt__SigningKey environment variable.");
        }

        if (!int.TryParse(
                configuration["Jwt:LifetimeMinutes"], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || minutes is < 1 or > MaxLifetimeMinutes)
        {
            throw new InvalidOperationException(
                $"Jwt:LifetimeMinutes must be a whole number from 1 to {MaxLifetimeMinutes}. "
                + "Set the Jwt__LifetimeMinutes environment variable.");
        }

        return new JwtSettings(key, TimeSpan.FromMinutes(minutes));
    }

    // The generated one would name the key, and could show it if its type changed.
    public override string ToString() => $"{nameof(JwtSettings)} {{ Lifetime = {Lifetime} }}";
}
