namespace OrderFlow.Core.Modules.Assistant.Application;

/// <summary>
/// The message goes to the log, so it must not have the question, the answer, the key or any text of the
/// provider, which may quote them.
/// </summary>
public sealed class LanguageModelException(string message) : Exception(message);
