using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Configurations;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public const string Schema = "auth";

    internal DbSet<UserPersistenceModel> Users => Set<UserPersistenceModel>();

    internal DbSet<SessionPersistenceModel> Sessions => Set<SessionPersistenceModel>();

    /// <summary>
    /// Every use of this context needs it. The default history of migrations belongs to the orders, and sharing
    /// it would mix the migrations of both.
    /// </summary>
    public static void KeepOwnHistory(NpgsqlDbContextOptionsBuilder options) =>
        options.MigrationsHistoryTable(HistoryRepository.DefaultTableName, Schema);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new SessionConfiguration());
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
    }
}
