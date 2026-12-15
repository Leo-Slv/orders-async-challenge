using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.UnitTests.Messaging;

public sealed class InboxMessageTests
{
    [Fact]
    public void Completion_is_recorded_in_utc()
    {
        var messageId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48");

        var message = new InboxMessage(
            "sample-consumer",
            messageId,
            new DateTimeOffset(2026, 12, 15, 10, 45, 30, TimeSpan.FromHours(-3)));

        message.Consumer.Should().Be("sample-consumer");
        message.MessageId.Should().Be(messageId);

        // Comparing DateTimeOffset values would ignore the offset.
        message.ProcessedAt.Offset.Should().Be(TimeSpan.Zero);
        message.ProcessedAt.DateTime.Should().Be(new DateTime(2026, 12, 15, 13, 45, 30));
    }
}
