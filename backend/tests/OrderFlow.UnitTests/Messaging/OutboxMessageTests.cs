using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.UnitTests.Messaging;

public sealed class OutboxMessageTests
{
    private static readonly SampleEvent Event = new(
        Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47"),
        Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48"),
        new DateTimeOffset(2026, 12, 15, 10, 45, 30, TimeSpan.FromHours(-3)));

    [Fact]
    public void Metadata_is_copied_from_the_event()
    {
        var message = OutboxMessage.From(Event);

        message.Id.Should().Be(Event.MessageId);
        message.CorrelationId.Should().Be(Event.SampleId);
        message.EventType.Should().Be("SampleHappened");
    }

    [Fact]
    public void Payload_has_only_the_content_declared_by_the_event()
    {
        var message = OutboxMessage.From(Event);

        message.Payload.Should().Be("""{"sampleId":"0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48"}""");
    }

    [Fact]
    public void Instant_is_converted_to_utc()
    {
        var message = OutboxMessage.From(Event);

        // Comparing DateTimeOffset values would ignore the offset.
        message.OccurredAt.Offset.Should().Be(TimeSpan.Zero);
        message.OccurredAt.DateTime.Should().Be(new DateTime(2026, 12, 15, 13, 45, 30));
    }

    [Fact]
    public void New_message_is_pending_and_free_to_be_claimed()
    {
        var message = OutboxMessage.From(Event);

        message.PublishedAt.Should().BeNull();
        message.ClaimId.Should().BeNull();
        message.LockedUntil.Should().BeNull();
        message.PublishAttempts.Should().Be(0);
    }

    [Fact]
    public void Trace_context_is_kept_when_there_is_one()
    {
        const string Context = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        OutboxMessage.From(Event, Context).TraceParent.Should().Be(Context);
        OutboxMessage.From(Event).TraceParent.Should().BeNull();
    }

    [Fact]
    public void Same_event_always_produces_the_same_message() =>
        OutboxMessage.From(Event).Should().BeEquivalentTo(OutboxMessage.From(Event));

    private sealed record SampleEvent(Guid MessageId, Guid SampleId, DateTimeOffset OccurredAt)
        : IntegrationEvent(MessageId, CorrelationId: SampleId, "SampleHappened", OccurredAt)
    {
        public override object Payload => new { SampleId };
    }
}
