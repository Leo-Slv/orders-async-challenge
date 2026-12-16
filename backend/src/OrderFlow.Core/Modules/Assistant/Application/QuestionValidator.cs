namespace OrderFlow.Core.Modules.Assistant.Application;

internal static class QuestionValidator
{
    /// <summary>Returns the message to show to the user, or null if the question, already trimmed, is valid.</summary>
    public static string? Validate(string? question) => question switch
    {
        null => "Informe a pergunta como texto.",
        "" => "A pergunta não pode ficar em branco.",
        // Counts an emoji as one character, as the orders do.
        _ when question.EnumerateRunes().Count() > AskQuestionUseCase.MaxQuestionLength =>
            $"A pergunta deve ter no máximo {AskQuestionUseCase.MaxQuestionLength} caracteres.",
        _ => null,
    };
}
