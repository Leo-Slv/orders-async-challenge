using OrderFlow.Core.Modules.Orders.Application.Abstractions;

namespace OrderFlow.Core.Modules.Orders.Infrastructure;

internal sealed class UuidV7Generator : IIdGenerator
{
    public Guid Create(DateTimeOffset instant) => Guid.CreateVersion7(instant);
}
