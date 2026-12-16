using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshTokenPersistenceModel>
{
    /// <summary>SHA-256 in hexadecimal.</summary>
    private const int HashLength = 64;

    public void Configure(EntityTypeBuilder<RefreshTokenPersistenceModel> builder)
    {
        builder.ToTable("refresh_tokens");

        builder.HasKey(token => token.TokenHash).HasName("pk_refresh_tokens");
        builder.Property(token => token.TokenHash)
            .HasColumnName("token_hash").HasMaxLength(HashLength).ValueGeneratedNever();
        builder.Property(token => token.SessionId).HasColumnName("session_id");
        builder.Property(token => token.CreatedAt).HasColumnName("created_at");
        builder.Property(token => token.UsedAt).HasColumnName("used_at");

        // Serves the removal of the tokens together with their session.
        builder.HasIndex(token => token.SessionId).HasDatabaseName("ix_refresh_tokens_session_id");
    }
}
