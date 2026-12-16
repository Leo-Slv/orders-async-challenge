using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Configurations;

internal sealed class SessionConfiguration : IEntityTypeConfiguration<SessionPersistenceModel>
{
    public void Configure(EntityTypeBuilder<SessionPersistenceModel> builder)
    {
        builder.ToTable("sessions");

        builder.HasKey(session => session.Id).HasName("pk_sessions");
        builder.Property(session => session.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(session => session.UserId).HasColumnName("user_id");
        builder.Property(session => session.CreatedAt).HasColumnName("created_at");
        builder.Property(session => session.ExpiresAt).HasColumnName("expires_at");
        builder.Property(session => session.RevokedAt).HasColumnName("revoked_at");
        builder.Property(session => session.Version).HasColumnName("version").IsConcurrencyToken();

        // Serves the removal of the expired sessions of a user.
        builder.HasIndex(session => session.UserId).HasDatabaseName("ix_sessions_user_id");
        builder.HasOne<UserPersistenceModel>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .HasConstraintName("fk_sessions_users");
        builder.HasMany(session => session.Tokens)
            .WithOne()
            .HasForeignKey(token => token.SessionId)
            .HasConstraintName("fk_refresh_tokens_sessions");
    }
}
