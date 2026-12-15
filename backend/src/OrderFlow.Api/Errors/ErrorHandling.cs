using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace OrderFlow.Api.Errors;

internal static class ErrorHandling
{
    public static IServiceCollection AddErrorHandling(this IServiceCollection services) =>
        // After the defaults of AddControllers, whichever is called first.
        services.PostConfigure<ApiBehaviorOptions>(options =>
        {
            // Statuses set by MVC keep an empty body, so that UseErrorHandling fills all of them alike.
            options.SuppressMapClientErrors = true;
            options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(DescribeInvalidInput(context));
        });

    /// <summary>
    /// Writes the responses directly instead of using AddProblemDetails, which leaves the body empty
    /// when the client does not list JSON in the Accept header.
    /// </summary>
    public static void UseErrorHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = HandleExceptionAsync });
        app.UseStatusCodePages(context =>
            ApiProblems.FromStatusCode(context.HttpContext.Response.StatusCode) is { } problem
                ? WriteAsync(context.HttpContext, problem)
                : Task.CompletedTask);
    }

    // The middleware has already logged the exception. Nothing from it goes into the response.
    private static Task HandleExceptionAsync(HttpContext context)
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        // The server throws this one when it refuses the body, for instance for being too large.
        return WriteAsync(
            context,
            exception is BadHttpRequestException ? ApiProblems.InvalidBody() : ApiProblems.InternalError());
    }

    // The framework's messages are replaced because they reveal details of the implementation.
    private static ApiProblem DescribeInvalidInput(ActionContext context)
    {
        var invalidRouteValues = context.ModelState
            .Where(entry => entry.Value!.Errors.Count > 0 && context.RouteData.Values.ContainsKey(entry.Key))
            .ToDictionary(entry => entry.Key, _ => new[] { "O identificador deve ser um UUID." });

        return invalidRouteValues.Count > 0
            ? ApiProblems.InvalidFields(invalidRouteValues)
            : ApiProblems.InvalidBody();
    }

    private static Task WriteAsync(HttpContext context, ApiProblem problem)
    {
        context.Response.StatusCode = problem.Status!.Value;

        return context.Response.WriteAsJsonAsync(
            problem, options: null, ApiProblems.ContentType, context.RequestAborted);
    }
}
