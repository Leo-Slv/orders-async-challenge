using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.Core.Modules.Orders.Infrastructure.Persistence;

/// <summary>Shares the DbContext of the orders, so that both are saved in the same transaction.</summary>
internal sealed class OrdersInbox(OrdersDbContext context) : IInbox
{
    public Task<bool> IsCompletedAsync(string consumer, Guid messageId, CancellationToken cancellationToken) =>
        context.InboxMessages.AnyAsync(
            message => message.Consumer == consumer && message.MessageId == messageId, cancellationToken);

    public void Complete(string consumer, Guid messageId, DateTimeOffset processedAt) =>
        context.InboxMessages.Add(new InboxMessage(consumer, messageId, processedAt));
}
