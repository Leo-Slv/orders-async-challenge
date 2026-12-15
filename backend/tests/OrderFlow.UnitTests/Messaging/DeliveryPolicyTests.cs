using OrderFlow.Core.Modules.Messaging.Infrastructure;

namespace OrderFlow.UnitTests.Messaging;

/// <summary>The integration tests shorten these times, so the real ones are verified here.</summary>
public sealed class DeliveryPolicyTests
{
    private static readonly DeliveryPolicy Policy = new();

    [Fact]
    public void Message_is_processed_up_to_five_times_with_growing_delays()
    {
        Policy.RetryDelays.Should().Equal(
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(2),
            TimeSpan.FromMinutes(10));
        Policy.MaxAttempts.Should().Be(5);
    }

    [Fact]
    public void Batch_is_published_well_before_its_lease_ends()
    {
        Policy.OutboxBatchSize.Should().Be(50);
        Policy.PublishTimeout.Should().Be(TimeSpan.FromSeconds(10));
        Policy.OutboxLease.Should().Be(TimeSpan.FromSeconds(60));
        Policy.OutboxPollInterval.Should().Be(TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 60)]
    [InlineData(int.MaxValue, 60)]
    public void Pause_after_a_failed_publication_doubles_up_to_one_minute(int attempts, int seconds) =>
        Policy.GetPublishPause(attempts).Should().Be(TimeSpan.FromSeconds(seconds));
}
