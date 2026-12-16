// The whole Responses API is marked as experimental in the .NET library, though not in the service (ADR 0013).
#pragma warning disable OPENAI001

using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text.Json;
using OpenAI.Responses;
using OrderFlow.Core.Modules.Assistant.Application;
using OrderFlow.Core.Modules.Assistant.Application.Abstractions;

namespace OrderFlow.Api.Modules.Assistant.Infrastructure;

/// <summary>Each question is sent whole, as the service is asked not to store anything.</summary>
internal sealed class OpenAiLanguageModel : ILanguageModel
{
    private const int MaxOutputTokens = 500;

    private readonly ResponsesClient _client;
    private readonly string _model;
    private readonly ILogger<OpenAiLanguageModel> _logger;

    public OpenAiLanguageModel(OpenAiSettings settings, ILogger<OpenAiLanguageModel> logger)
    {
        _logger = logger;
        _model = settings.Model;
        var options = new ResponsesClientOptions { RetryPolicy = new ClientRetryPolicy(maxRetries: 1) };
        if (settings.Endpoint is not null)
        {
            options.Endpoint = settings.Endpoint;
        }

        _client = new ResponsesClient(new ApiKeyCredential(settings.ApiKey), options);
    }

    public async Task<IReadOnlyList<ToolCall>> ChooseToolsAsync(
        ModelRequest request,
        CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            request,
            [ResponseItem.CreateUserMessageItem(request.Question)],
            ResponseToolChoice.CreateAutoChoice(),
            cancellationToken);

        return
        [
            .. response.OutputItems
                .OfType<FunctionCallResponseItem>()
                .Select(call => new ToolCall(call.CallId, call.FunctionName, call.FunctionArguments.ToString())),
        ];
    }

    public async Task<string> WriteAnswerAsync(
        ModelRequest request,
        IReadOnlyList<ToolOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            request,
            [
                ResponseItem.CreateUserMessageItem(request.Question),
                .. outcomes.Select(outcome => new FunctionCallResponseItem(
                    outcome.Call.Id, outcome.Call.Name, BinaryData.FromString(outcome.Call.Arguments))),
                .. outcomes.Select(outcome =>
                    ResponseItem.CreateFunctionCallOutputItem(outcome.Call.Id, outcome.Result)),
            ],
            ResponseToolChoice.CreateNoneChoice(),
            cancellationToken);

        var text = response.GetOutputText()?.Trim();

        // A refusal has no text either.
        return string.IsNullOrEmpty(text) ? throw new LanguageModelException("OpenAI returned no text.") : text;
    }

    private async Task<ResponseResult> SendAsync(
        ModelRequest request,
        IEnumerable<ResponseItem> input,
        ResponseToolChoice toolChoice,
        CancellationToken cancellationToken)
    {
        var options = new CreateResponseOptions(_model, input)
        {
            Instructions = request.Instructions,
            ToolChoice = toolChoice,
            MaxOutputTokenCount = MaxOutputTokens,
            // Choosing among four queries needs no reasoning, which would cost time and tokens.
            ReasoningOptions = new ResponseReasoningOptions { ReasoningEffortLevel = ResponseReasoningEffortLevel.None },
            StoredOutputEnabled = false,
        };
        foreach (var tool in request.Tools)
        {
            options.Tools.Add(ResponseTool.CreateFunctionTool(
                tool.Name,
                BinaryData.FromString(tool.ParametersSchema),
                strictModeEnabled: true,
                tool.Description));
        }

        ResponseResult response;
        try
        {
            response = await _client.CreateResponseAsync(options, cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception)
        {
            throw new LanguageModelException(Describe(exception));
        }

        // What each question costs, without anything of what it says.
        _logger.LogInformation(
            "OpenAI used {InputTokens} input and {OutputTokens} output tokens.",
            response.Usage?.InputTokenCount,
            response.Usage?.OutputTokenCount);

        return response.Status == ResponseStatus.Completed
            ? response
            : throw new LanguageModelException($"OpenAI returned a response with status {response.Status}.");
    }

    /// <summary>Leaves out the messages of the service, which may quote part of the key or of the question.</summary>
    private static string Describe(Exception exception) => exception switch
    {
        ClientResultException { Status: > 0 } refused =>
            $"OpenAI answered with status {refused.Status} and code {ReadErrorCode(refused) ?? "unknown"}.",
        // After the retry, there is one exception per attempt.
        AggregateException { InnerException: { } inner } => Describe(inner),
        _ => $"the request to OpenAI failed with {exception.GetType().Name}.",
    };

    private static string? ReadErrorCode(ClientResultException exception)
    {
        try
        {
            using var body = JsonDocument.Parse(exception.GetRawResponse()!.Content);
            var code = body.RootElement.GetProperty("error").GetProperty("code").GetString();

            // The codes are identifiers, such as insufficient_quota. Anything else is not repeated.
            return code is { Length: <= 60 } && code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '_')
                ? code
                : null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }
}
