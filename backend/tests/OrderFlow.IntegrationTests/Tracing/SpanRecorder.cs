using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace OrderFlow.IntegrationTests.Tracing;

/// <summary>Keeps the spans that the real instrumentation of the API and of the worker would export.</summary>
internal sealed class SpanRecorder
{
    // The sources are global, so each span of this process ends in both hosts.
    private readonly ConcurrentDictionary<ActivitySpanId, Activity> _spans = new();

    public IReadOnlyList<Activity> Spans => [.. _spans.Values.OrderBy(span => span.StartTimeUtc)];

    public void AddTo(IServiceCollection services) =>
        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(new Processor(this)));

    /// <summary>The spans of the only trace that mentions the order.</summary>
    public IReadOnlyList<Activity> TraceOf(Guid orderId)
    {
        var spans = Spans;
        var traces = spans
            .Where(span => Equals(span.GetTagItem("messaging.message.conversation_id"), orderId.ToString()))
            .Select(span => span.TraceId)
            .Distinct()
            .ToList();
        traces.Should().HaveCountLessThanOrEqualTo(1, "an order has a single trace");

        return [.. spans.Where(span => traces.Contains(span.TraceId))];
    }

    private sealed class Processor(SpanRecorder recorder) : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data) => recorder._spans.TryAdd(data.SpanId, data);
    }
}
