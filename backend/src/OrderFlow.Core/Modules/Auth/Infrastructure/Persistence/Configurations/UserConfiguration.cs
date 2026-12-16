using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderFlow.Core.Modules.Auth.Domain;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<UserPersistenceModel>
{
    public const string UniqueEmail = "ux_users_email";

    public void Configure(EntityTypeBuilder<UserPersistenceModel> builder)
    {
        builder.ToTable("users");

        builder.HasKey(user => user.Id).HasName("pk_users");
        builder.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(user => user.Name).HasColumnName("name").HasMaxLength(User.MaxNameLength);
        builder.Property(user => user.Email).HasColumnName("email").HasMaxLength(User.MaxEmailLength);
        builder.Property(user => user.PasswordHash).HasColumnName("password_hash");
        builder.Property(user => user.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(user => user.Email).IsUnique().HasDatabaseName(UniqueEmail);
    }
}
