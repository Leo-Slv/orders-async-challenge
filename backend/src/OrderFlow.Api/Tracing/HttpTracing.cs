using OpenTelemetry.Trace;
using OrderFlow.Api.Modules.Orders.Presentation.Realtime;

namespace OrderFlow.Api.Tracing;

public static class HttpTracing
{
    /// <summary>
    /// Traces the requests, except the health checks, which repeat all the time, and the connections to the
    /// hub, which last as long as the page is open.
    /// </summary>
    public static TracerProviderBuilder AddHttpInstrumentation(this TracerProviderBuilder tracing) =>
        tracing.AddAspNetCoreInstrumentation(options => options.Filter = context =>
            !context.Request.Path.StartsWithSegments("/health")
            && !context.Request.Path.StartsWithSegments(OrderRealtime.Path));
}
