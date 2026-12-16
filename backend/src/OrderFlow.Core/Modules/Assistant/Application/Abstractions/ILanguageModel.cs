namespace OrderFlow.Core.Modules.Assistant.Application.Abstractions;

/// <summary>
/// Understands the question and writes the answer. It never reaches the data: it can only name queries,
/// which the application checks and runs.
/// </summary>
/// <exception cref="LanguageModelException">The model did not give a usable response.</exception>
public interface ILanguageModel
{
    /// <summary>Returns the queries that answer the question, or none. Nothing in them has been checked.</summary>
    Task<IReadOnlyList<ToolCall>> ChooseToolsAsync(
        ModelRequest request,
        CancellationToken cancellationToken);

    /// <summary>Writes the answer from the results of the queries that were chosen.</summary>
    Task<string> WriteAnswerAsync(
        ModelRequest request,
        IReadOnlyList<ToolOutcome> outcomes,
        CancellationToken cancellationToken);
}

public sealed record ModelRequest(string Instructions, string Question, IReadOnlyList<ToolDefinition> Tools);

/// <param name="ParametersSchema">The JSON Schema of the arguments.</param>
public sealed record ToolDefinition(string Name, string Description, string ParametersSchema);

/// <param name="Id">Given by the model, to relate the result to the call.</param>
/// <param name="Arguments">The JSON as written by the model.</param>
public sealed record ToolCall(string Id, string Name, string Arguments);

public sealed record ToolOutcome(ToolCall Call, string Result);
