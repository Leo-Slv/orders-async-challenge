using Microsoft.Extensions.Logging;
using OrderFlow.Core.Modules.Assistant.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts;

namespace OrderFlow.Core.Modules.Assistant.Application;

/// <param name="orders">Where the numbers come from.</param>
/// <param name="clock">Defines what today and this month are.</param>
/// <param name="settings">The limits of a question.</param>
/// <param name="logger">Never receives the question or the answer.</param>
/// <param name="model">Not registered when the assistant is turned off.</param>
public sealed class AskQuestionUseCase(
    IOrderAnalytics orders,
    TimeProvider clock,
    AssistantSettings settings,
    ILogger<AskQuestionUseCase> logger,
    ILanguageModel? model = null)
{
    /// <summary>In Unicode characters.</summary>
    public const int MaxQuestionLength = 300;

    public bool IsAvailable => model is not null;

    public async Task<AskQuestionResult> ExecuteAsync(string? question, CancellationToken cancellationToken)
    {
        if (model is null)
        {
            return new AskQuestionResult.Unavailable();
        }

        question = question?.Trim();
        if (QuestionValidator.Validate(question) is { } error)
        {
            return new AskQuestionResult.Invalid(error);
        }

        using var timeout = new CancellationTokenSource(settings.Timeout);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            return await AnswerAsync(model, question!, limit.Token);
        }
        catch (LanguageModelException exception)
        {
            logger.LogWarning("The assistant could not answer: {Reason}", exception.Message);
            return new AskQuestionResult.Failed();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The assistant could not answer in {Timeout}.", settings.Timeout);
            return new AskQuestionResult.TimedOut();
        }
    }

    private async Task<AskQuestionResult> AnswerAsync(
        ILanguageModel languageModel,
        string question,
        CancellationToken cancellationToken)
    {
        var request = new ModelRequest(AssistantPrompt.Instructions, question, QueryCatalog.Definitions);
        var calls = await languageModel.ChooseToolsAsync(request, cancellationToken);
        if (calls.Count == 0)
        {
            return new AskQuestionResult.Answered(AssistantPrompt.OutOfScope, []);
        }

        // All of them are checked before any of them runs.
        var queries = calls
            .Select(call => QueryCatalog.Read(call)
                ?? throw new LanguageModelException("the model asked for a query that does not exist."))
            .ToList();

        // One at a time, because they share a connection. The same instant defines the periods of all of them.
        var now = clock.GetUtcNow();
        var results = new Dictionary<(string, Period?), QueryResult>();
        var data = new List<QueryResult>();
        foreach (var query in queries.DistinctBy(query => query.Key))
        {
            var result = await query.RunAsync(orders, now, cancellationToken);
            results.Add(query.Key, result);
            data.Add(result);
        }

        var outcomes = calls
            .Zip(queries, (call, query) => new ToolOutcome(call, ResultText.Describe(results[query.Key])))
            .ToList();

        return new AskQuestionResult.Answered(
            await languageModel.WriteAnswerAsync(request, outcomes, cancellationToken),
            data);
    }
}
