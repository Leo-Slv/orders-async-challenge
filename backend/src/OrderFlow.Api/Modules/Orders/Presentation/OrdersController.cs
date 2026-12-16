using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrderFlow.Api.Errors;
using OrderFlow.Core.Modules.Orders.Application;

namespace OrderFlow.Api.Modules.Orders.Presentation;

[ApiController]
[Route("orders")]
[ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblems.ContentType)]
[ProducesResponseType<ApiProblem>(StatusCodes.Status500InternalServerError, ApiProblems.ContentType)]
public sealed class OrdersController : ControllerBase
{
    [HttpPost]
    [EndpointSummary("Cria um pedido")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status415UnsupportedMediaType, ApiProblems.ContentType)]
    public async Task<IActionResult> Create(
        // Without Allow, a missing body would be refused for its content type, with 415.
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateOrderRequest request,
        [FromServices] CreateOrderUseCase createOrder,
        CancellationToken cancellationToken)
    {
        var result = await createOrder.ExecuteAsync(OrderPresenter.ToCommand(request), cancellationToken);

        return result switch
        {
            CreateOrderResult.Created created =>
                Created($"/orders/{created.Order.Id}", OrderPresenter.ToResponse(created.Order)),
            CreateOrderResult.Invalid invalid => BadRequest(ApiProblems.InvalidFields(invalid.Errors)),
            _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
        };
    }

    [HttpGet]
    [EndpointSummary("Lista todos os pedidos, do mais recente ao mais antigo")]
    [ProducesResponseType<IReadOnlyList<OrderResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> List(
        [FromServices] ListOrdersUseCase listOrders,
        CancellationToken cancellationToken)
    {
        var orders = await listOrders.ExecuteAsync(cancellationToken);

        return Ok(orders.Select(OrderPresenter.ToResponse).ToList());
    }

    [HttpGet("{id}")]
    [EndpointSummary("Detalha um pedido, com o histórico de status")]
    [ProducesResponseType<OrderDetailsResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblems.ContentType)]
    public async Task<IActionResult> Get(
        Guid id,
        [FromServices] GetOrderUseCase getOrder,
        CancellationToken cancellationToken)
    {
        var order = await getOrder.ExecuteAsync(id, cancellationToken);

        return order is null ? NotFound(ApiProblems.OrderNotFound()) : Ok(OrderPresenter.ToResponse(order));
    }
}
