using Microsoft.Net.Http.Headers;

namespace OrderFlow.Api.Cors;

/// <summary>Lets the pages of the web application, and no others, call the API from the browser.</summary>
internal static class WebOriginCors
{
    private const string Setting = "Cors:WebOrigin";

    // The Authorization header makes the browser ask for permission first. Without this, it would ask again
    // before almost every periodic reading.
    private static readonly TimeSpan PermissionCache = TimeSpan.FromHours(1);

    /// <summary>Without the setting, the API starts and no origin is allowed.</summary>
    public static IServiceCollection AddWebOriginCors(this IServiceCollection services, IConfiguration configuration)
    {
        // Read here, and not inside the options, so that an invalid value prevents the startup.
        var origin = ReadOrigin(configuration);

        services.AddSingleton(new WebOrigin(origin));

        return services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            if (origin is not null)
            {
                policy.WithOrigins(origin)
                    .WithMethods(HttpMethods.Get, HttpMethods.Post)
                    .WithHeaders(HeaderNames.ContentType, HeaderNames.Authorization)
                    // For the cookie of the session, which only the routes of authentication receive.
                    .AllowCredentials()
                    .SetPreflightMaxAge(PermissionCache);
            }
        }));
    }

    /// <summary>
    /// Refuses, with 403, the requests to the path that come from the pages of any other origin. CORS does not
    /// protect WebSockets: the browser opens them to any address and leaves the check of the origin to the server.
    /// Nor does it stop a request without a body, which would carry the cookie of the session: CORS only keeps
    /// the other page from reading the response.
    /// </summary>
    /// <remarks>
    /// Clients that are not browsers send no origin and are accepted. <c>WebSocketOptions.AllowedOrigins</c> is
    /// not used because, when empty, it accepts every origin.
    /// </remarks>
    public static IApplicationBuilder UseWebOriginCheck(this IApplicationBuilder app, PathString path)
    {
        var allowed = app.ApplicationServices.GetRequiredService<WebOrigin>().Value;

        return app.Use((context, next) =>
        {
            var origin = context.Request.Headers.Origin;
            if (!context.Request.Path.StartsWithSegments(path)
                || origin.Count == 0
                || (allowed is not null && origin == allowed))
            {
                return next(context);
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        });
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

/// <param name="Value">Already validated. Null when no origin is allowed.</param>
internal sealed record WebOrigin(string? Value);
