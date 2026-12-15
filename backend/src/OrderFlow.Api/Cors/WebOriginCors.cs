using Microsoft.Net.Http.Headers;

namespace OrderFlow.Api.Cors;

/// <summary>Lets the pages of the web application, and no others, call the API from the browser.</summary>
internal static class WebOriginCors
{
    private const string Setting = "Cors:WebOrigin";

    /// <summary>Without the setting, the API starts and no origin is allowed.</summary>
    public static IServiceCollection AddWebOriginCors(this IServiceCollection services, IConfiguration configuration)
    {
        // Read here, and not inside the options, so that an invalid value prevents the startup.
        var origin = ReadOrigin(configuration);

        return services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            if (origin is not null)
            {
                policy.WithOrigins(origin)
                    .WithMethods(HttpMethods.Get, HttpMethods.Post)
                    .WithHeaders(HeaderNames.ContentType);
            }
        }));
    }

    private static string? ReadOrigin(IConfiguration configuration)
    {
        var value = configuration[Setting];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6)
            || !HasOnlySchemeHostAndPort(value))
        {
            // Never quotes the value, which may contain credentials.
            throw new InvalidOperationException(
                $"{Setting} must be a single http or https origin with only scheme, host and port, "
                + "such as http://localhost:3000. Set the Cors__WebOrigin environment variable.");
        }

        // The browser sends the origin in lower case and without the default port, and the comparison is exact.
        return uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
    }

    // Checks the text because Uri hides some differences, such as a final slash or surrounding spaces.
    private static bool HasOnlySchemeHostAndPort(string value)
    {
        var schemeEnd = value.IndexOf("://", StringComparison.Ordinal);

        return schemeEnd > 0
            && !value.Any(char.IsWhiteSpace)
            && value.AsSpan(schemeEnd + 3).IndexOfAny(@"/\?#@") < 0;
    }
}
