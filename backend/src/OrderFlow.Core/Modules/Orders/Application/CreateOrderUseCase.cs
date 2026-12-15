using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

public sealed class CreateOrderUseCase(
    IOrderRepository orders,
    IOutbox outbox,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock)
{
    public async Task<CreateOrderResult> ExecuteAsync(CreateOrderCommand command, CancellationToken cancellationToken)
    {
        var errors = CreateOrderValidator.Validate(command);
        if (errors.Count > 0)
        {
            return new CreateOrderResult.Invalid(errors);
        }

        var now = clock.GetUtcNow();
        var order = Order.Create(ids.Create(now), command.Customer!, command.Product!, command.Amount!.Value, now);

        orders.Add(order);
        // The broker is not called here: the event is published later, from the outbox.
        outbox.Enqueue(new OrderCreated(ids.Create(now), order.Id, order.CreatedAt));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateOrderResult.Created(new OrderSummary(
            order.Id,
            order.Customer,
            order.Product,
            order.Amount,
            order.Status,
            order.CreatedAt,
            order.Version));
    }
}
