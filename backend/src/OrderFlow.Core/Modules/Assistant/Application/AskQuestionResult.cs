namespace OrderFlow.Core.Modules.Assistant.Application;

public abstract record AskQuestionResult
{
    private AskQuestionResult()
    {
    }

    /// <param name="Text">Written by the model from the data, or a fixed text when there is none.</param>
    /// <param name="Data">Empty when no query answers the question.</param>
    public sealed record Answered(string Text, IReadOnlyList<QueryResult> Data) : AskQuestionResult;

    /// <param name="Error">Ready to be shown to the user.</param>
    public sealed record Invalid(string Error) : AskQuestionResult;

    /// <summary>The assistant is turned off.</summary>
    public sealed record Unavailable : AskQuestionResult;

    public sealed record Failed : AskQuestionResult;

    public sealed record TimedOut : AskQuestionResult;
}
