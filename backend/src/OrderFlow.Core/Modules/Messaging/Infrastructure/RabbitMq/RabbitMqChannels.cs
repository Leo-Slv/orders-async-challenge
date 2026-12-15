using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

internal static class RabbitMqChannels
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Opens a channel where publishing waits for the broker's confirmation, and fails if the message is
    /// refused or, being mandatory, reaches no queue.
    /// </summary>
    public static Task<IChannel> CreatePublishingChannelAsync(
        this IConnection connection,
        CancellationToken cancellationToken) =>
        connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);

    /// <summary>Closes the channel without failing, and without waiting long for a broker that does not answer.</summary>
    public static async Task CloseQuietlyAsync(this IChannel channel) =>
        await Task.Run(() => channel.DisposeAsync().AsTask())
            .WaitAsync(CloseTimeout)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}
