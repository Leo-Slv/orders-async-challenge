using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

internal sealed class UserRepository(AuthDbContext context) : IUserRepository
{
    public void Add(User user) => context.Users.Add(new UserPersistenceModel
    {
        Id = user.Id,
        Name = user.Name,
        Email = user.Email,
        PasswordHash = user.PasswordHash,
        CreatedAt = user.CreatedAt,
    });

    public Task<User?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        FindAsync(user => user.Id == id, cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        FindAsync(user => user.Email == email, cancellationToken);

    public void Update(User user)
    {
        var tracked = context.Users.Local.FindEntry(user.Id)
            ?? throw new InvalidOperationException("The user was not loaded by this repository.");

        tracked.Entity.PasswordHash = user.PasswordHash;
    }

    private async Task<User?> FindAsync(
        Expression<Func<UserPersistenceModel, bool>> condition,
        CancellationToken cancellationToken)
    {
        var model = await context.Users.SingleOrDefaultAsync(condition, cancellationToken);

        return model is null
            ? null
            : User.Rehydrate(model.Id, model.Name, model.Email, model.PasswordHash, model.CreatedAt);
    }
}
