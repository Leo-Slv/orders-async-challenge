using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrderFlow.Api.Errors;
using OrderFlow.Api.Json;
using OrderFlow.Api.Modules.Auth.Infrastructure;
using OrderFlow.Core.Modules.Auth.Application;

namespace OrderFlow.Api.Modules.Auth.Presentation;

[ApiController]
[AllowAnonymous]
[Route("auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ApiProblem>(StatusCodes.Status500InternalServerError, ApiProblems.ContentType)]
public sealed class AuthController(AccessTokenIssuer accessTokens, RefreshCookie cookie) : ControllerBase
{
    /// <summary>Checked for their origin, because they act on a cookie that the browser sends by itself.</summary>
    internal const string RefreshPath = "/auth/refresh";
    internal const string LogoutPath = "/auth/logout";

    [HttpPost("register")]
    [EndpointSummary("Cria uma conta e abre uma sessão")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status201Created, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status415UnsupportedMediaType, ApiProblems.ContentType)]
    public async Task<IActionResult> Register(
        // Without Allow, a missing body would be refused for its content type, with 415.
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RegisterRequest request,
        [FromServices] RegisterUserUseCase registerUser,
        CancellationToken cancellationToken)
    {
        var result = await registerUser.ExecuteAsync(
            new RegisterUserCommand(
                JsonText.Read(request.Name), JsonText.Read(request.Email), JsonText.Read(request.Password)),
            cancellationToken);

        return result switch
        {
            RegisterUserResult.Registered registered => Start(StatusCodes.Status201Created, registered.Session),
            RegisterUserResult.Invalid invalid => Problem(ApiProblems.InvalidFields(invalid.Errors)),
            RegisterUserResult.EmailTaken => Problem(ApiProblems.EmailAlreadyRegistered()),
            _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
        };
    }

    [HttpPost("login")]
    [EndpointSummary("Abre uma sessão")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status415UnsupportedMediaType, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status429TooManyRequests, ApiProblems.ContentType)]
    public async Task<IActionResult> Login(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] LoginRequest request,
        [FromServices] LoginUseCase login,
        CancellationToken cancellationToken)
    {
        var result = await login.ExecuteAsync(
            new LoginCommand(JsonText.Read(request.Email), JsonText.Read(request.Password)), cancellationToken);

        return result switch
        {
            LoginResult.LoggedIn loggedIn => Start(StatusCodes.Status200OK, loggedIn.Session),
            LoginResult.Invalid invalid => Problem(ApiProblems.InvalidFields(invalid.Errors)),
            LoginResult.WrongCredentials => Problem(ApiProblems.InvalidCredentials()),
            LoginResult.TooManyAttempts => Problem(ApiProblems.LoginRateLimited()),
            _ => throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}."),
        };
    }

    [HttpPost("refresh")]
    [EndpointSummary("Renova a sessão do cookie, que é trocado")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblems.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblems.ContentType)]
    public async Task<IActionResult> Refresh(
        [FromServices] RenewSessionUseCase renewSession,
        CancellationToken cancellationToken)
    {
        var result = await renewSession.ExecuteAsync(cookie.Read(Request), cancellationToken);

        switch (result)
        {
            case RenewSessionResult.Renewed renewed:
                return Start(StatusCodes.Status200OK, renewed.Session);
            case RenewSessionResult.Conflict:
                // The browser may already have the new cookie, so it is left alone.
                return Problem(ApiProblems.RefreshConflict());
            case RenewSessionResult.Ended:
                cookie.Delete(Response);
                return Problem(ApiProblems.SessionExpired());
            default:
                throw new InvalidOperationException($"Unexpected result: {result.GetType().Name}.");
        }
    }

    [HttpPost("logout")]
    [EndpointSummary("Encerra a sessão do cookie, que é apagado")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        [FromServices] LogoutUseCase logout,
        CancellationToken cancellationToken)
    {
        await logout.ExecuteAsync(cookie.Read(Request), cancellationToken);
        cookie.Delete(Response);

        return NoContent();
    }

    private ObjectResult Start(int status, OpenedSession session)
    {
        var accessToken = accessTokens.Issue(session.UserId);
        cookie.Write(Response, session);

        return StatusCode(status, new SessionResponse(
            accessToken.Value, (int)accessToken.Lifetime.TotalSeconds, new UserResponse(session.UserName)));
    }

    private ObjectResult Problem(ApiProblem problem) => StatusCode(problem.Status!.Value, problem);
}
