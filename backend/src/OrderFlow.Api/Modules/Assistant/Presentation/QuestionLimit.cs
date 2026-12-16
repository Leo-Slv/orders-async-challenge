using Microsoft.AspNetCore.RateLimiting;

namespace OrderFlow.Api.Modules.Assistant.Presentation;

/// <summary>Every question is paid for, so all the users together can only make a few per minute.</summary>
internal static class QuestionLimit
{
    public const string Policy = "assistant-questions";
    public const int QuestionsPerMinute = 10;

    public static IServiceCollection AddQuestionLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter(Policy, limiter =>
            {
                limiter.PermitLimit = QuestionsPerMinute;
                limiter.Window = TimeSpan.FromMinutes(1);
            });
        });
}
