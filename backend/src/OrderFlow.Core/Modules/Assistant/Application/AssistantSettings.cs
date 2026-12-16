namespace OrderFlow.Core.Modules.Assistant.Application;

/// <param name="Timeout">For the whole question, with every call to the model and to the database.</param>
public sealed record AssistantSettings(TimeSpan Timeout);
