using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

/// <summary>Lets <c>dotnet ef migrations</c> run without a database or a connection string.</summary>
internal sealed class AuthDbContextFactory : IDesignTimeDbContextFactory<AuthDbContext>
{
    public AuthDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(AuthDbContext.KeepOwnHistory).Options);
}
