using OrderFlow.Api.Cors;
using OrderFlow.Core.Modules.Auth.Application;

namespace OrderFlow.Api.Modules.Auth.Presentation;

/// <summary>Keeps the refresh token in the browser, out of the reach of the scripts of the page.</summary>
public sealed class RefreshCookie
{
    /// <summary>Where the cookie is sent: not to the orders, to the hub or to the pages.</summary>
    internal const string Path = "/auth";

    private const string Name = "orderflow_refresh";

    private readonly bool _secure;

    /// <summary>
    /// The pages and the API always use the same scheme, or the browser would block the requests. On
    /// http://localhost, not every browser accepts a Secure cookie.
    /// </summary>
    internal RefreshCookie(WebOrigin webOrigin) =>
        _secure = webOrigin.Value?.StartsWith("https://", StringComparison.Ordinal) ?? false;

    internal string? Read(HttpRequest request) => request.Cookies[Name];

    internal void Write(HttpResponse response, OpenedSession session)
    {
        var options = CreateOptions();
        options.Expires = session.ExpiresAt;
        response.Cookies.Append(Name, session.RefreshToken, options);
    }

    internal void Delete(HttpResponse response) => response.Cookies.Delete(Name, CreateOptions());

    private CookieOptions CreateOptions() => new()
    {
        HttpOnly = true,
        // The port does not count, so the pages and the API on localhost are the same site.
        SameSite = SameSiteMode.Strict,
        Secure = _secure,
        Path = Path,
    };
}
