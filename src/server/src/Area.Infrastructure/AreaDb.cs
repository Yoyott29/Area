using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Area.Infrastructure;

/// <summary>
/// The AREA database. Every table, index and constraint below is the model the team
/// validated in explorations/db/schema.sql and on the database model page; this file
/// is its EF Core transcription, and the first migration must produce the same SQL.
/// </summary>
public class AreaDb(DbContextOptions<AreaDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<UserIdentity> UserIdentities => Set<UserIdentity>();

    public DbSet<EmailConfirmation> EmailConfirmations => Set<EmailConfirmation>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<OAuthState> OAuthStates => Set<OAuthState>();

    public DbSet<UserService> UserServices => Set<UserService>();

    // The entity is AreaRow, not Area: "Area" is also the root namespace, and a type
    // named Area inside namespace Area.* is unreadable in code that uses both.
    public DbSet<AreaRow> Areas => Set<AreaRow>();

    public DbSet<SeenEvent> SeenEvents => Set<SeenEvent>();

    public DbSet<Run> Runs => Set<Run>();

    public DbSet<RunStep> RunSteps => Set<RunStep>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        // ---------- Accounts ----------

        model.Entity<User>(e =>
        {
            e.ToTable("users", t => t.HasCheckConstraint("users_locale_check", "locale IN ('en', 'fr')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Email).IsRequired();
            e.HasIndex(x => x.Email).IsUnique().HasDatabaseName("users_email_key");
            e.Property(x => x.Locale).HasDefaultValueSql("'en'");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        });

        model.Entity<UserIdentity>(e =>
        {
            e.ToTable("user_identities");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.HasIndex(x => new { x.Provider, x.Subject }).IsUnique()
                .HasDatabaseName("user_identities_provider_subject_key");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<EmailConfirmation>(e =>
        {
            e.ToTable("email_confirmations");
            e.HasKey(x => x.TokenHash);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.TokenHash).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("refresh_tokens_token_hash_key");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- Connected services ----------

        model.Entity<OAuthState>(e =>
        {
            e.ToTable("oauth_states");
            e.HasKey(x => x.State);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<UserService>(e =>
        {
            e.ToTable("user_services",
                t => t.HasCheckConstraint("user_services_status_check",
                    "status IN ('active', 'needs_reconnect')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.AccessTokenEnc).HasColumnType("bytea");
            e.Property(x => x.RefreshTokenEnc).HasColumnType("bytea");
            e.Property(x => x.Status).HasDefaultValueSql("'active'");
            e.Property(x => x.KeyVersion).HasDefaultValue("1");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.UserId, x.ServiceId, x.ExternalAccount }).IsUnique()
                .HasDatabaseName("user_services_user_id_service_id_external_account_key");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- AREAs ----------

        model.Entity<AreaRow>(e =>
        {
            e.ToTable("areas", t =>
            {
                t.HasCheckConstraint("areas_poll_interval_seconds_check", "poll_interval_seconds >= 60");
                t.HasCheckConstraint("areas_retry_max_attempts_check",
                    $"retry_max_attempts BETWEEN {AreaRow.MinRetryAttempts} AND {AreaRow.MaxRetryAttempts}");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Definition).HasColumnType("jsonb");
            e.Property(x => x.TriggerState).HasColumnType("jsonb").HasDefaultValueSql("'{}'");
            e.Property(x => x.Enabled).HasDefaultValue(true);
            e.Property(x => x.DefinitionVersion).HasDefaultValue(1);
            e.Property(x => x.PollIntervalSeconds).HasDefaultValue(300);
            e.Property(x => x.NextPollAt).HasDefaultValueSql("now()");
            e.Property(x => x.NotifyOnFailure).HasDefaultValue(false);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");

            // "Which enabled AREAs must be polled now?" - asked every few seconds,
            // so the index only holds the enabled rows.
            e.HasIndex(x => x.NextPollAt).HasDatabaseName("areas_due_idx").HasFilter("enabled");
            e.HasIndex(x => x.UserId).HasDatabaseName("areas_user_idx");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- Execution ----------

        model.Entity<SeenEvent>(e =>
        {
            e.ToTable("seen_events");
            e.HasKey(x => new { x.AreaId, x.EventKey });
            e.Property(x => x.SeenAt).HasDefaultValueSql("now()");
            e.HasOne<AreaRow>().WithMany().HasForeignKey(x => x.AreaId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Run>(e =>
        {
            e.ToTable("runs", t =>
            {
                t.HasCheckConstraint("runs_status_check",
                    "status IN ('queued', 'running', 'waiting_retry', 'succeeded', 'failed', 'dead_letter')");
                t.HasCheckConstraint("runs_branch_check", "branch IN ('then', 'else')");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.DefinitionSnapshot).HasColumnType("jsonb");
            e.Property(x => x.TriggerOutput).HasColumnType("jsonb");
            e.Property(x => x.Status).HasDefaultValueSql("'queued'");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

            // "Which runs may be picked up now?" and "show me this AREA's history".
            e.HasIndex(x => new { x.Status, x.NextAttemptAt }).HasDatabaseName("runs_todo_idx");
            e.HasIndex(x => new { x.AreaId, x.CreatedAt }).HasDatabaseName("runs_history_idx")
                .IsDescending(false, true);
            e.HasOne<AreaRow>().WithMany().HasForeignKey(x => x.AreaId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<RunStep>(e =>
        {
            e.ToTable("run_steps",
                t => t.HasCheckConstraint("run_steps_status_check",
                    "status IN ('running', 'succeeded', 'failed', 'unknown')"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
            e.Property(x => x.Status).HasDefaultValueSql("'running'");
            e.Property(x => x.Attempts).HasDefaultValue(0);
            e.Property(x => x.IdempotencyKey).IsRequired();
            e.Property(x => x.Input).HasColumnType("jsonb");
            e.Property(x => x.Output).HasColumnType("jsonb");
            e.Property(x => x.StartedAt).HasDefaultValueSql("now()");

            e.HasIndex(x => x.IdempotencyKey).IsUnique()
                .HasDatabaseName("run_steps_idempotency_key_key");
            e.HasIndex(x => new { x.RunId, x.NodeId }).IsUnique()
                .HasDatabaseName("run_steps_run_id_node_id_key");
            e.HasOne<Run>().WithMany().HasForeignKey(x => x.RunId).IsRequired()
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- Names, everywhere ----------

        // Column names follow the validated SQL: snake_case. Primary keys, foreign keys
        // and unique indexes get the names PostgreSQL would have chosen itself, so the
        // migration and explorations/db/schema.sql stay comparable line by line.
        foreach (var entity in model.Model.GetEntityTypes())
        {
            var table = entity.GetTableName() ?? entity.ClrType.Name;
            foreach (var property in entity.GetProperties())
            {
                if (property.GetColumnName() == property.Name)
                {
                    property.SetColumnName(ToSnakeCase(property.Name));
                }
            }

            foreach (var key in entity.GetKeys())
            {
                if (key.IsPrimaryKey())
                {
                    key.SetName($"{table}_pkey");
                }
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                var columns = string.Join("_", foreignKey.Properties.Select(p => p.GetColumnName()));
                foreignKey.SetConstraintName($"{table}_{columns}_fkey");
            }

            // EF adds an index behind every foreign key. PostgreSQL does not do that on its
            // own, and without one every "DELETE FROM users CASCADE" would scan the child
            // tables, so these four indexes stay - they are just given the same shape of name
            // as everything else here.
            foreach (var index in entity.GetIndexes())
            {
                if (index.GetDatabaseName()?.StartsWith("IX_", StringComparison.Ordinal) == true)
                {
                    var indexed = string.Join("_", index.Properties.Select(p => p.GetColumnName()));
                    index.SetDatabaseName($"{table}_{indexed}_idx");
                }
            }
        }
    }

    private static string ToSnakeCase(string name)
    {
        var builder = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (!char.IsUpper(name[i - 1]) || i + 1 < name.Length && char.IsLower(name[i + 1])))
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
