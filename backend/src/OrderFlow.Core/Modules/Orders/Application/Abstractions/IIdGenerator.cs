namespace OrderFlow.Core.Modules.Orders.Application.Abstractions;

public interface IIdGenerator
{
    /// <summary>Creates a unique id that sorts by the given instant.</summary>
    Guid Create(DateTimeOffset instant);
}
