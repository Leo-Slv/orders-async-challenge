using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OrderFlow.Core.Shared.Health;

/// <summary>
/// Public body of the health endpoints. It carries only names and statuses: descriptions
/// and exceptions in the report may reveal addresses.
/// </summary>
public sealed record HealthResponse(string Status, IReadOnlyList<HealthCheckResponse> Checks)
{
    public static HealthResponse From(HealthReport report) => new(
        report.Status.ToString(),
        [.. report.Entries.Select(entry => new HealthCheckResponse(entry.Key, entry.Value.Status.ToString()))]);
}

public sealed record HealthCheckResponse(string Name, string Status);
