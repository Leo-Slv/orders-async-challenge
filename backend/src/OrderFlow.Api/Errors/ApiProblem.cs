using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace OrderFlow.Api.Errors;

/// <summary>The body of every error response. Clients decide by the code, never by the texts.</summary>
public sealed class ApiProblem : ProblemDetails
{
    public required string Code { get; init; }

    /// <summary>The messages of each invalid field, ready to be shown to the user.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }
}
