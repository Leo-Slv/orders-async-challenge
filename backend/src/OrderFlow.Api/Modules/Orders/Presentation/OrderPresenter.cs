using System.Text.Json;
using OrderFlow.Api.Json;
using OrderFlow.Core.Modules.Orders.Application;

namespace OrderFlow.Api.Modules.Orders.Presentation;

/// <summary>Translates between the HTTP contract and the use cases.</summary>
internal static class OrderPresenter
{
    public static CreateOrderCommand ToCommand(CreateOrderRequest request) =>
        new(JsonText.Read(request.Customer), JsonText.Read(request.Product), ReadNumber(request.Amount));

    public static OrderResponse ToResponse(OrderSummary order) => new(
        order.Id,
        order.Customer,
        order.Product,
        order.Amount,
        order.Status,
        order.CreatedAt.UtcDateTime,
        order.Version);

    public static OrderDetailsResponse ToResponse(OrderDetails order) => new(
        order.Summary.Id,
        order.Summary.Customer,
        order.Summary.Product,
        order.Summary.Amount,
        order.Summary.Status,
        order.Summary.CreatedAt.UtcDateTime,
        order.Summary.Version,
        [.. order.History.Select(change => new OrderStatusChangeResponse(change.Status, change.OccurredAt.UtcDateTime))]);

    private static decimal? ReadNumber(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.Number || !field.TryGetDecimal(out var number))
        {
            return null;
        }

        try
        {
            // Decimal rounds what exceeds its 28 digits, which would hide decimal places that must be refused.
            return JsonElement.DeepEquals(field, JsonSerializer.SerializeToElement(number)) ? number : null;
        }
        catch (ArgumentOutOfRangeException)
        {
            // The exponent is too large to compare, as in 1e-99999999999.
            return null;
        }
    }
}
