using System.Text.Json;

namespace OrderFlow.Api.Modules.Orders.Presentation;

/// <summary>
/// The fields stay as raw JSON because the serializer stops at the first one of the wrong type, and the
/// response must report every invalid field. <see cref="CreateOrderRequestSchema"/> documents their types.
/// </summary>
public sealed record CreateOrderRequest(JsonElement Customer, JsonElement Product, JsonElement Amount);
