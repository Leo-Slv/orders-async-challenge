using System.Diagnostics;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure;

/// <summary>Complements the traces of the RabbitMQ client, which cover the publication and the delivery.</summary>
internal static class MessagingTracing
{
    public const string SourceName = "OrderFlow.Messaging";

    private static readonly ActivitySource Source = new(SourceName);

    /// <summary>Continues the trace of the operation that stored the message, or starts one if there is none.</summary>
    public static Activity? StartRelay(OutboxMessage message)
    {
        // An invalid context leaves the default one, which has no parent.
        ActivityContext.TryParse(message.TraceParent, traceState: null, isRemote: true, out var parent);
        var activity = Source.StartActivity($"relay {message.EventType}", ActivityKind.Internal, parent);
        activity?.SetTag("messaging.message.id", message.Id.ToString());
        activity?.SetTag("messaging.message.conversation_id", message.CorrelationId.ToString());
        activity?.SetTag("orderflow.publish_attempt", message.PublishAttempts);

        return activity;
    }

    /// <summary>Only the type of the exception: its message may reveal internal details.</summary>
    public static void SetFailure(Activity? activity, Exception exception)
    {
        activity?.SetStatus(ActivityStatusCode.Error);
        activity?.SetTag("error.type", exception.GetType().FullName);
    }
}
