using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application;

public sealed class LoginUseCase(
    IUserRepository users,
    ISessionRepository sessions,
    IAuthUnitOfWork unitOfWork,
    IPasswordHasher passwords,
    ILoginLimit limit,
    TimeProvider clock)
{
    public async Task<LoginResult> ExecuteAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var errors = CredentialsValidator.Validate(command);
        if (errors.Count > 0)
        {
            return new LoginResult.Invalid(errors);
        }

        var email = User.NormalizeEmail(command.Email!);
        if (!limit.TryEnter(email))
        {
            return new LoginResult.TooManyAttempts();
        }

        var user = await users.FindByEmailAsync(email, cancellationToken);
        // Also without a user, so that both failures take the same time.
        var check = passwords.Check(user?.PasswordHash, command.Password!);
        if (user is null || check == PasswordCheck.Wrong)
        {
            return new LoginResult.WrongCredentials();
        }

        if (check == PasswordCheck.RightWithOldHash)
        {
            user.UpgradePasswordHash(passwords.Hash(command.Password!));
            users.Update(user);
        }

        var now = clock.GetUtcNow();
        await sessions.RemoveExpiredAsync(user.Id, now, cancellationToken);
        var token = RefreshTokenValue.Create();
        var session = Session.Open(Guid.CreateVersion7(now), user.Id, RefreshTokenValue.Hash(token), now);
        sessions.Add(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new LoginResult.LoggedIn(new OpenedSession(user.Id, user.Name, token, session.ExpiresAt));
    }
}
