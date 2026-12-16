using System.Text.Json;
using System.Text.Json.Serialization;
using OrderFlow.Core.Modules.Assistant.Application;

namespace OrderFlow.Api.Modules.Assistant.Presentation;

/// <param name="Available">False when the assistant is turned off.</param>
public sealed record AssistantResponse(bool Available);

/// <summary>Raw JSON so that the wrong type is reported as an error of the field, as in the orders.</summary>
public sealed record AskQuestionRequest(JsonElement Question);

/// <param name="Answer">Plain text.</param>
/// <param name="Data">What the answer is based on. Empty when no query answers the question.</param>
public sealed record AnswerResponse(string Answer, IReadOnlyList<QueryResultResponse> Data);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "query")]
[JsonDerivedType(typeof(CreatedOrdersResponse), "CreatedOrders")]
[JsonDerivedType(typeof(OrdersByStatusResponse), "OrdersByStatus")]
[JsonDerivedType(typeof(ApprovalTimeResponse), "ApprovalTime")]
[JsonDerivedType(typeof(CompletedTotalResponse), "CompletedTotal")]
public abstract record QueryResultResponse;

public sealed record CreatedOrdersResponse(Period Period, int Count) : QueryResultResponse;

public sealed record OrdersByStatusResponse(int Pending, int Processing, int Completed) : QueryResultResponse;

public sealed record ApprovalTimeResponse(Period Period, int Count, decimal? AverageSeconds) : QueryResultResponse;

public sealed record CompletedTotalResponse(Period Period, int Count, decimal Total) : QueryResultResponse;
