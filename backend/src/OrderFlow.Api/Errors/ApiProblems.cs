using System.Net.Mime;

namespace OrderFlow.Api.Errors;

/// <summary>Every error the API can answer with.</summary>
internal static class ApiProblems
{
    public const string ContentType = MediaTypeNames.Application.ProblemJson;

    public static ApiProblem InvalidFields(IReadOnlyDictionary<string, string[]> errors) => new()
    {
        Title = "Dados inválidos.",
        Status = StatusCodes.Status400BadRequest,
        Code = "validation_error",
        Errors = errors,
    };

    public static ApiProblem InvalidBody() => new()
    {
        Title = "Dados inválidos.",
        Detail = "O corpo da requisição deve ser um objeto JSON válido.",
        Status = StatusCodes.Status400BadRequest,
        Code = "validation_error",
    };

    public static ApiProblem OrderNotFound() => new()
    {
        Title = "Pedido não encontrado.",
        Status = StatusCodes.Status404NotFound,
        Code = "order_not_found",
    };

    public static ApiProblem InternalError() => new()
    {
        Title = "Ocorreu um erro inesperado.",
        Status = StatusCodes.Status500InternalServerError,
        Code = "internal_error",
    };

    public static ApiProblem AssistantFailed() => new()
    {
        Title = "O assistente não conseguiu responder.",
        Status = StatusCodes.Status502BadGateway,
        Code = "assistant_failed",
    };

    public static ApiProblem AssistantUnavailable() => new()
    {
        Title = "O assistente está desativado.",
        Status = StatusCodes.Status503ServiceUnavailable,
        Code = "assistant_unavailable",
    };

    public static ApiProblem AssistantTimeout() => new()
    {
        Title = "O assistente demorou demais para responder.",
        Status = StatusCodes.Status504GatewayTimeout,
        Code = "assistant_timeout",
    };

    /// <summary>Describes a status set by the framework without a body, or returns null if it is not known.</summary>
    public static ApiProblem? FromStatusCode(int statusCode) => statusCode switch
    {
        StatusCodes.Status404NotFound => new ApiProblem
        {
            Title = "Endereço não encontrado.",
            Status = statusCode,
            Code = "not_found",
        },
        StatusCodes.Status405MethodNotAllowed => new ApiProblem
        {
            Title = "Método não suportado neste endereço.",
            Status = statusCode,
            Code = "method_not_allowed",
        },
        StatusCodes.Status415UnsupportedMediaType => new ApiProblem
        {
            Title = "O conteúdo deve ser enviado como JSON.",
            Status = statusCode,
            Code = "unsupported_media_type",
        },
        // Only the questions have a limit.
        StatusCodes.Status429TooManyRequests => new ApiProblem
        {
            Title = "Muitas perguntas em pouco tempo.",
            Status = statusCode,
            Code = "assistant_rate_limited",
        },
        _ => null,
    };
}
