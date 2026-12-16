using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.Core.Modules.Auth.Application;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Configurations;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

internal sealed class AuthUnitOfWork(AuthDbContext context) : IAuthUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            // EF Core runs each SaveChanges in one transaction.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // Otherwise the next reading would return what is in memory, and not what is stored.
            context.ChangeTracker.Clear();
            throw new SessionChangedException(exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: UserConfiguration.UniqueEmail,
        })
        {
            context.ChangeTracker.Clear();
            throw new EmailTakenException(exception);
        }
    }
}
