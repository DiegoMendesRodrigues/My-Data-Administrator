using Microsoft.EntityFrameworkCore;
using MyDataAdministrator.Infrastructure.Persistence.Sqlite.Records;

namespace MyDataAdministrator.Infrastructure.Persistence.Sqlite;

/// <summary>
/// Local SQLite database: profiles, SQL history and preferences now; workspaces, tasks and audit as
/// their features arrive (DADS §14). Tables are added only by migrations.
/// </summary>
public sealed class MdaDbContext(DbContextOptions<MdaDbContext> options) : DbContext(options)
{
    internal DbSet<ConnectionProfileRecord> ConnectionProfiles => Set<ConnectionProfileRecord>();

    internal DbSet<QueryHistoryRecord> QueryHistory => Set<QueryHistoryRecord>();

    internal DbSet<AuditEventRecord> AuditEvents => Set<AuditEventRecord>();

    internal DbSet<MetricSampleRecord> MetricSamples => Set<MetricSampleRecord>();

    internal DbSet<AlertRuleRecord> AlertRules => Set<AlertRuleRecord>();

    internal DbSet<BackupRunRecord> BackupRuns => Set<BackupRunRecord>();

    internal DbSet<ScheduledTaskRecord> ScheduledTasks => Set<ScheduledTaskRecord>();

    internal DbSet<ScheduledRunRecord> ScheduledRuns => Set<ScheduledRunRecord>();

    internal DbSet<AlertEventRecord> AlertEvents => Set<AlertEventRecord>();

    internal DbSet<MigrationRunRecord> MigrationRuns => Set<MigrationRunRecord>();

    internal DbSet<EditorDraftRecord> EditorDrafts => Set<EditorDraftRecord>();

    internal DbSet<PreferenceRecord> Preferences => Set<PreferenceRecord>();

    internal DbSet<AiProviderRecord> AiProviders => Set<AiProviderRecord>();

    internal DbSet<AiConsentRecord> AiConsents => Set<AiConsentRecord>();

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
            e.Property(x => x.ProviderOptions).HasColumnName("provider_options");
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            e.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
            e.HasIndex(x => x.Name).HasDatabaseName("ix_connection_profiles_name");
        });

        modelBuilder.Entity<QueryHistoryRecord>(e =>
        {
            e.ToTable("query_history", t =>
                t.HasCheckConstraint("ck_query_history_text_truncated", "text_truncated IN (0,1)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.ConnectorId).HasColumnName("connector_id");
            e.Property(x => x.SqlText).HasColumnName("sql_text");
            e.Property(x => x.SqlHash).HasColumnName("sql_hash");
            e.Property(x => x.TextTruncated).HasColumnName("text_truncated").HasDefaultValue(false);
            e.Property(x => x.StatementCount).HasColumnName("statement_count").HasDefaultValue(1);
            e.Property(x => x.Outcome).HasColumnName("outcome");
            e.Property(x => x.DurationMilliseconds).HasColumnName("duration_ms");
            e.Property(x => x.RowsAffected).HasColumnName("rows_affected");
            e.Property(x => x.ErrorCode).HasColumnName("error_code");
            e.Property(x => x.ExecutedAtUtc).HasColumnName("executed_at_utc");
            e.HasOne<ConnectionProfileRecord>()
                .WithMany()
                .HasForeignKey(x => x.ConnectionId)
                .OnDelete(DeleteBehavior.SetNull);

            // The list and the retention go by time and then by id: with both in the index nothing is sorted.
            e.HasIndex(x => new { x.ExecutedAtUtc, x.Id }).HasDatabaseName("ix_query_history_executed_at_utc");
            e.HasIndex(x => new { x.ConnectionId, x.ExecutedAtUtc, x.Id }).HasDatabaseName("ix_query_history_connection_id");
        });

        modelBuilder.Entity<AuditEventRecord>(e =>
        {
            e.ToTable("audit_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Operation).HasColumnName("operation");
            e.Property(x => x.Target).HasColumnName("target");
            e.Property(x => x.Outcome).HasColumnName("outcome");
            e.Property(x => x.OccurredAtUtc).HasColumnName("occurred_at_utc");
            e.Property(x => x.CorrelationId).HasColumnName("correlation_id");
            e.Property(x => x.DetailsJson).HasColumnName("details_json");
            e.HasOne<ConnectionProfileRecord>()
                .WithMany()
                .HasForeignKey(x => x.ConnectionId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.OccurredAtUtc).HasDatabaseName("ix_audit_events_occurred_at_utc");
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_audit_events_connection_id");
        });

        modelBuilder.Entity<MetricSampleRecord>(e =>
        {
            e.ToTable("metric_samples");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Metric).HasColumnName("metric");
            e.Property(x => x.Value).HasColumnName("value");
            e.Property(x => x.Granularity).HasColumnName("granularity");
            e.Property(x => x.SampledAtUtc).HasColumnName("sampled_at_utc");
            e.HasOne<ConnectionProfileRecord>()
                .WithMany()
                .HasForeignKey(x => x.ConnectionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ConnectionId, x.SampledAtUtc }).HasDatabaseName("ix_metric_samples_connection_sampled");
            e.HasIndex(x => x.SampledAtUtc).HasDatabaseName("ix_metric_samples_sampled_at_utc");
        });

        modelBuilder.Entity<AlertRuleRecord>(e =>
        {
            e.ToTable("alert_rules", t =>
            {
                t.HasCheckConstraint("ck_alert_rules_comparator", "comparator IN ('gt','lt')");
                t.HasCheckConstraint("ck_alert_rules_flags", "enabled IN (0,1) AND firing IN (0,1)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Metric).HasColumnName("metric");
            e.Property(x => x.Comparator).HasColumnName("comparator");
            e.Property(x => x.Threshold).HasColumnName("threshold");
            e.Property(x => x.WindowSeconds).HasColumnName("window_seconds");
            e.Property(x => x.Enabled).HasColumnName("enabled");
            e.Property(x => x.Firing).HasColumnName("firing");
            e.Property(x => x.SilencedUntilUtc).HasColumnName("silenced_until_utc");
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            e.HasOne<ConnectionProfileRecord>().WithMany().HasForeignKey(x => x.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_alert_rules_connection_id");
        });

        modelBuilder.Entity<ScheduledTaskRecord>(e =>
        {
            e.ToTable("scheduled_tasks", t =>
            {
                t.HasCheckConstraint("ck_scheduled_tasks_kind", "kind IN ('query','backup')");
                t.HasCheckConstraint("ck_scheduled_tasks_schedule", "schedule_kind IN ('interval','daily','weekly')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Kind).HasColumnName("kind");
            e.Property(x => x.Payload).HasColumnName("payload");
            e.Property(x => x.ScheduleKind).HasColumnName("schedule_kind");
            e.Property(x => x.IntervalSeconds).HasColumnName("interval_seconds");
            e.Property(x => x.TimeOfDayMinutes).HasColumnName("time_of_day_minutes");
            e.Property(x => x.DayOfWeek).HasColumnName("day_of_week");
            e.Property(x => x.Enabled).HasColumnName("enabled");
            e.Property(x => x.TimeoutSeconds).HasColumnName("timeout_seconds");
            e.Property(x => x.MaxAttempts).HasColumnName("max_attempts");
            e.Property(x => x.RetryWaitSeconds).HasColumnName("retry_wait_seconds");
            e.Property(x => x.AllowProduction).HasColumnName("allow_production");
            e.Property(x => x.NextRunUtc).HasColumnName("next_run_utc");
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            e.HasOne<ConnectionProfileRecord>().WithMany().HasForeignKey(x => x.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_scheduled_tasks_connection_id");
        });

        modelBuilder.Entity<ScheduledRunRecord>(e =>
        {
            e.ToTable("scheduled_runs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.TaskId).HasColumnName("task_id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.TaskName).HasColumnName("task_name");
            e.Property(x => x.StartedAtUtc).HasColumnName("started_at_utc");
            e.Property(x => x.DurationMilliseconds).HasColumnName("duration_ms");
            e.Property(x => x.Outcome).HasColumnName("outcome");
            e.Property(x => x.Attempts).HasColumnName("attempts");
            e.Property(x => x.ErrorCode).HasColumnName("error_code");
            e.Property(x => x.Rows).HasColumnName("row_count");
            e.HasOne<ScheduledTaskRecord>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.StartedAtUtc).HasDatabaseName("ix_scheduled_runs_started_at_utc");
            e.HasIndex(x => x.TaskId).HasDatabaseName("ix_scheduled_runs_task_id");
        });

        modelBuilder.Entity<AiProviderRecord>(e =>
        {
            e.ToTable("ai_providers", t => t.HasCheckConstraint("ck_ai_providers_remote", "is_remote IN (0,1)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Kind).HasColumnName("kind");
            e.Property(x => x.DisplayName).HasColumnName("display_name");
            e.Property(x => x.Endpoint).HasColumnName("endpoint");
            e.Property(x => x.Model).HasColumnName("model");
            e.Property(x => x.IsRemote).HasColumnName("is_remote");
            e.Property(x => x.SecretProvider).HasColumnName("secret_provider");
            e.Property(x => x.SecretKey).HasColumnName("secret_key");
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
            e.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
        });

        modelBuilder.Entity<AiConsentRecord>(e =>
        {
            e.ToTable("ai_consents");
            e.HasKey(x => x.ProviderId);
            e.Property(x => x.ProviderId).HasColumnName("provider_id");
            e.Property(x => x.EndpointHash).HasColumnName("endpoint_hash");
            e.Property(x => x.GrantedAtUtc).HasColumnName("granted_at_utc");
            e.HasOne<AiProviderRecord>().WithOne().HasForeignKey<AiConsentRecord>(x => x.ProviderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BackupRunRecord>(e =>
        {
            e.ToTable("backup_runs", t => t.HasCheckConstraint("ck_backup_runs_kind", "kind IN ('backup','restore')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Kind).HasColumnName("kind");
            e.Property(x => x.Path).HasColumnName("path");
            e.Property(x => x.Outcome).HasColumnName("outcome");
            e.Property(x => x.Verified).HasColumnName("verified");
            e.Property(x => x.ErrorCode).HasColumnName("error_code");
            e.Property(x => x.StartedAtUtc).HasColumnName("started_at_utc");
            e.Property(x => x.DurationMilliseconds).HasColumnName("duration_ms");
            e.HasOne<ConnectionProfileRecord>().WithMany().HasForeignKey(x => x.ConnectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.StartedAtUtc).HasDatabaseName("ix_backup_runs_started_at_utc");
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_backup_runs_connection_id");
        });

        modelBuilder.Entity<AlertEventRecord>(e =>
        {
            e.ToTable("alert_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            e.Property(x => x.RuleId).HasColumnName("rule_id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.Metric).HasColumnName("metric");
            e.Property(x => x.State).HasColumnName("state");
            e.Property(x => x.Value).HasColumnName("value");
            e.Property(x => x.AtUtc).HasColumnName("at_utc");
            e.HasOne<AlertRuleRecord>().WithMany().HasForeignKey(x => x.RuleId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.AtUtc).HasDatabaseName("ix_alert_events_at_utc");
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_alert_events_connection_id");
        });

        modelBuilder.Entity<MigrationRunRecord>(e =>
        {
            e.ToTable("migration_runs", t => t.HasCheckConstraint("ck_migration_runs_destructive", "destructive IN (0,1)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.StartedAtUtc).HasColumnName("started_at_utc");
            e.Property(x => x.Status).HasColumnName("status");
            e.Property(x => x.StepsTotal).HasColumnName("steps_total");
            e.Property(x => x.StepsApplied).HasColumnName("steps_applied");
            e.Property(x => x.Destructive).HasColumnName("destructive");
            e.Property(x => x.ScriptHash).HasColumnName("script_hash");
            e.Property(x => x.ErrorCode).HasColumnName("error_code");
            e.HasOne<ConnectionProfileRecord>()
                .WithMany()
                .HasForeignKey(x => x.ConnectionId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.StartedAtUtc).HasDatabaseName("ix_migration_runs_started_at_utc");
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_migration_runs_connection_id");
        });

        modelBuilder.Entity<EditorDraftRecord>(e =>
        {
            e.ToTable("editor_drafts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.ConnectionId).HasColumnName("connection_id");
            e.Property(x => x.ConnectorId).HasColumnName("connector_id");
            e.Property(x => x.Title).HasColumnName("title");
            e.Property(x => x.FilePath).HasColumnName("file_path");
            e.Property(x => x.SqlText).HasColumnName("sql_text");
            e.Property(x => x.CaretOffset).HasColumnName("caret_offset");
            e.Property(x => x.SortOrder).HasColumnName("sort_order");
            e.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
            e.HasOne<ConnectionProfileRecord>()
                .WithMany()
                .HasForeignKey(x => x.ConnectionId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ConnectionId).HasDatabaseName("ix_editor_drafts_connection_id");
        });

        modelBuilder.Entity<PreferenceRecord>(e =>
        {
            e.ToTable("preferences");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasColumnName("key");
            e.Property(x => x.Value).HasColumnName("value");
            e.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
        });
    }
}
