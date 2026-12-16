using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using OrderFlow.Api.Errors;
using OrderFlow.Api.Json;
using OrderFlow.Core.Modules.Assistant.Application;

namespace OrderFlow.Api.Modules.Assistant.Presentation;

[ApiController]
[Route("assistant")]
[ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblems.ContentType)]
[ProducesResponseType<ApiProblem>(StatusCodes.Status500InternalServerError, ApiProblems.ContentType)]
public sealed class AssistantController(AskQuestionUseCase askQuestion) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Informa se o assistente está ativo")]
    [ProducesResponseType<AssistantResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public IActionResult Get() => Ok(new AssistantResponse(askQuestion.IsAvailable));

    [HttpPost("questions")]
    [EnableRateLimiting(QuestionLimit.Policy)]
    [EndpointSummary("Responde uma pergunta sobre os pedidos")]
    [ProducesResponseType<AnswerResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status415UnsupportedMediaType, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status429TooManyRequests, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status502BadGateway, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status503ServiceUnavailable, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status504GatewayTimeout, ApiProblems.ContentType)]
    public async Task<IActionResult> Ask(
        // Without Allow, a missing body would be refused for its content type, with 415.
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AskQuestionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await askQuestion.ExecuteAsync(JsonText.Read(request.Question), cancellationToken);

        return result switch
        {
            AskQuestionResult.Answered answered => Ok(AssistantPresenter.ToResponse(answered)),
            AskQuestionResult.Invalid invalid => BadRequest(ApiProblems.InvalidFields(
                new Dictionary<string, string[]> { ["question"] = [invalid.Error] })),
            AskQuestionResult.Unavailable => Problem(ApiProblems.AssistantUnavailable()),
            AskQuestionResult.Failed => Problem(ApiProblems.AssistantFailed()),
            AskQuestionResult.TimedOut => Problem(ApiProblems.AssistantTimeout()),
            _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
        };
    }

    private ObjectResult Problem(ApiProblem problem) => StatusCode(problem.Status!.Value, problem);
}
