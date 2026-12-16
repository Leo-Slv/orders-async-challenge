using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace OrderFlow.Core.Shared.Tracing;

public static class TracingDependencyInjection
{
    /// <summary>The standard variable, which the exporter also reads by itself.</summary>
    private const string Endpoint = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// Exports the traces of the executable, with those of the database. Without an endpoint, nothing is
    /// registered. An endpoint that does not respond only loses the traces.
    /// </summary>
    /// <param name="services">The services of the executable.</param>
    /// <param name="configuration">Where the endpoint comes from.</param>
    /// <param name="serviceName">Identifies the executable in the traces.</param>
    /// <param name="configure">Adds what only this executable has to trace.</param>
    public static IServiceCollection AddTracing(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName,
        Action<TracerProviderBuilder> configure)
    {
        var endpoint = configuration[Endpoint];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return services;
        }

        // The exporter would silently replace an invalid value with its default.
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"{Endpoint} must be an absolute HTTP address, or empty.");
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                configure(tracing.AddNpgsql());
                tracing.AddOtlpExporter();
            });

        return services;
    }
}
