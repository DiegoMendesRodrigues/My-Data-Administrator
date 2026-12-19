using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Local SQLite database: profiles now; history, workspaces, tasks and audit as their features
/// arrive (DADS §14). Tables are added only by migrations.
/// </summary>
public sealed class MdaDbContext(DbContextOptions<MdaDbContext> options) : DbContext(options)
{
    internal DbSet<ConnectionProfileRecord> ConnectionProfiles => Set<ConnectionProfileRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<ConnectionProfileRecord>(e =>
        {
            e.ToTable("connection_profiles", t =>
            {
                t.HasCheckConstraint("ck_connection_profiles_is_read_only", "is_read_only IN (0,1)");
                t.HasCheckConstraint("ck_connection_profiles_require_tls", "require_tls IN (0,1)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.ConnectorId).HasColumnName("connector_id");
            e.Property(x => x.Environment).HasColumnName("environment");
            e.Property(x => x.AuthenticationKind).HasColumnName("authentication_kind");
            e.Property(x => x.Endpoint).HasColumnName("endpoint");
            e.Property(x => x.DatabaseOrCatalog).HasColumnName("database_or_catalog");
            e.Property(x => x.UserName).HasColumnName("user_name");
            e.Property(x => x.SecretProvider).HasColumnName("secret_provider");
            e.Property(x => x.SecretKey).HasColumnName("secret_key");
            e.Property(x => x.IsReadOnly).HasColumnName("is_read_only").HasDefaultValue(false);
            e.Property(x => x.RequireTls).HasColumnName("require_tls").HasDefaultValue(true);
            e.Property(x => x.ConnectTimeoutSeconds).HasColumnName("connect_timeout_seconds").HasDefaultValue(15);
            e.Property(x => x.GroupName).HasColumnName("group_name");
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            e.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
            e.HasIndex(x => x.Name).HasDatabaseName("ix_connection_profiles_name");
        });
    }
}
