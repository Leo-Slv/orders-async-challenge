using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application;

/// <summary>Creates a user and already opens a session.</summary>
public sealed class RegisterUserUseCase(
    IUserRepository users,
    ISessionRepository sessions,
    IAuthUnitOfWork unitOfWork,
    IPasswordHasher passwords,
    TimeProvider clock)
{
    public async Task<RegisterUserResult> ExecuteAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken)
    {
        var errors = CredentialsValidator.Validate(command);
        if (errors.Count > 0)
        {
            return new RegisterUserResult.Invalid(errors);
        }

        // Avoids the cost of the hash in the usual case. Between two requests, the unique index decides.
        if (await users.FindByEmailAsync(User.NormalizeEmail(command.Email!), cancellationToken) is not null)
        {
            return new RegisterUserResult.EmailTaken();
        }

        var now = clock.GetUtcNow();
        var user = User.Create(
            Guid.CreateVersion7(now), command.Name!, command.Email!, passwords.Hash(command.Password!), now);
        var token = RefreshTokenValue.Create();
        var session = Session.Open(Guid.CreateVersion7(now), user.Id, RefreshTokenValue.Hash(token), now);

        users.Add(user);
        sessions.Add(session);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (EmailTakenException)
        {
            return new RegisterUserResult.EmailTaken();
        }

        return new RegisterUserResult.Registered(new OpenedSession(user.Id, user.Name, token, session.ExpiresAt));
    }
}
