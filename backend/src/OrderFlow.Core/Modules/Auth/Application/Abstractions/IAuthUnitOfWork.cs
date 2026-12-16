namespace OrderFlow.Core.Modules.Auth.Application.Abstractions;

public interface IAuthUnitOfWork
{
    /// <summary>Saves everything in one transaction. After an exception, what was loaded must be read again.</summary>
    /// <exception cref="SessionChangedException">Another request changed the same session first.</exception>
    /// <exception cref="EmailTakenException">Another user has the same e-mail.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
