using OrderFlow.Core.Modules.Assistant.Application;

namespace OrderFlow.Api.Modules.Assistant.Presentation;

internal static class AssistantPresenter
{
    public static AnswerResponse ToResponse(AskQuestionResult.Answered answer) =>
        new(answer.Text, [.. answer.Data.Select(ToResponse)]);

    private static QueryResultResponse ToResponse(QueryResult result) => result switch
    {
        QueryResult.CreatedOrders created => new CreatedOrdersResponse(created.Period, created.Count),
        QueryResult.OrdersByStatus status =>
            new OrdersByStatusResponse(status.Pending, status.Processing, status.Completed),
        QueryResult.ApprovalTime time => new ApprovalTimeResponse(time.Period, time.Count, time.AverageSeconds),
        QueryResult.CompletedTotal completed =>
            new CompletedTotalResponse(completed.Period, completed.Count, completed.Total),
        _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
    };
}
