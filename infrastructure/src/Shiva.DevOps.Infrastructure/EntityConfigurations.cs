using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

internal static class Checks
{
    public static string EnumIn<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})";

    public const string Hex = "~ '^([0-9a-f]{40}|[0-9a-f]{64})$'";
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("projects", t =>
        {
            t.HasCheckConstraint("ck_projects_status", Checks.EnumIn<ProjectStatus>("status"));
            t.HasCheckConstraint("ck_projects_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
            t.HasCheckConstraint("ck_projects_version", "version >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(Project.CodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(Project.NameMaxLength).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class ProjectMembershipConfiguration : IEntityTypeConfiguration<ProjectMembership>
{
    public void Configure(EntityTypeBuilder<ProjectMembership> b)
    {
        b.ToTable("project_memberships", t => t.HasCheckConstraint("ck_project_memberships_role", Checks.EnumIn<ProjectRole>("role")));
        b.HasKey(x => new { x.ProjectId, x.UserId });
        b.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.UserId);
    }
}

internal sealed class GitHubAccountConfiguration : IEntityTypeConfiguration<GitHubAccount>
{
    public void Configure(EntityTypeBuilder<GitHubAccount> b)
    {
        b.ToTable("github_accounts", t =>
        {
            t.HasCheckConstraint("ck_github_accounts_external_id", "external_id > 0");
            t.HasCheckConstraint("ck_github_accounts_provider", Checks.EnumIn<ProviderKind>("provider"));
            t.HasCheckConstraint("ck_github_accounts_type", Checks.EnumIn<GitHubAccountType>("account_type"));
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.AccountType).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Login).HasMaxLength(39).IsRequired();
        b.HasIndex(x => new { x.Provider, x.ExternalId }).IsUnique();
    }
}

internal sealed class GitHubInstallationConfiguration : IEntityTypeConfiguration<GitHubInstallation>
{
    public void Configure(EntityTypeBuilder<GitHubInstallation> b)
    {
        b.ToTable("github_installations", t =>
        {
            t.HasCheckConstraint("ck_github_installations_installation_id", "installation_id > 0");
            t.HasCheckConstraint("ck_github_installations_mode", Checks.EnumIn<ProviderMode>("provider_mode"));
            t.HasCheckConstraint("ck_github_installations_status", Checks.EnumIn<InstallationStatus>("status"));
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.AppRegistrationRef).HasMaxLength(100).IsRequired();
        b.Property(x => x.ProviderMode).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.HasOne<GitHubAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.AppRegistrationRef, x.InstallationId }).IsUnique();
    }
}

internal sealed class RepositoryConfiguration : IEntityTypeConfiguration<Repository>
{
    public void Configure(EntityTypeBuilder<Repository> b)
    {
        b.ToTable("repositories", t =>
        {
            t.HasCheckConstraint("ck_repositories_external_id", "external_id > 0");
            t.HasCheckConstraint("ck_repositories_provider", Checks.EnumIn<ProviderKind>("provider"));
            t.HasCheckConstraint("ck_repositories_visibility", Checks.EnumIn<RepositoryVisibility>("visibility"));
            t.HasCheckConstraint("ck_repositories_mode", Checks.EnumIn<ProviderMode>("provider_mode"));
            t.HasCheckConstraint("ck_repositories_version", "version >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Visibility).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ProviderMode).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(Repository.NameMaxLength).IsRequired();
        b.Property(x => x.DefaultBranch).HasMaxLength(255).IsRequired();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<GitHubAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Provider, x.ExternalId }).IsUnique();
    }
}

internal sealed class ProjectRepositoryConfiguration : IEntityTypeConfiguration<ProjectRepository>
{
    public void Configure(EntityTypeBuilder<ProjectRepository> b)
    {
        b.ToTable("project_repositories");
        b.HasKey(x => new { x.ProjectId, x.RepositoryId });
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.RepositoryId);
    }
}

internal sealed class InstallationRepositoryConfiguration : IEntityTypeConfiguration<InstallationRepository>
{
    public void Configure(EntityTypeBuilder<InstallationRepository> b)
    {
        b.ToTable("installation_repositories", t => t.HasCheckConstraint("ck_installation_repositories_access", Checks.EnumIn<AccessState>("access_state")));
        b.HasKey(x => new { x.InstallationId, x.RepositoryId });
        b.Property(x => x.AccessState).HasConversion<string>().HasMaxLength(16);
        b.HasOne<GitHubInstallation>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.RepositoryId);
    }
}

internal sealed class RepositoryRefConfiguration : IEntityTypeConfiguration<RepositoryRef>
{
    public void Configure(EntityTypeBuilder<RepositoryRef> b)
    {
        b.ToTable("repository_refs", t =>
        {
            t.HasCheckConstraint("ck_repository_refs_commit", "commit_sha " + Checks.Hex);
            t.HasCheckConstraint("ck_repository_refs_tree", "tree_sha IS NULL OR tree_sha " + Checks.Hex);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.RefName).HasMaxLength(255).IsRequired();
        b.Property(x => x.CommitSha).HasMaxLength(64).IsRequired();
        b.Property(x => x.TreeSha).HasMaxLength(64);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RepositoryId, x.RefName }).IsUnique();
    }
}

internal sealed class PullRequestObservationConfiguration : IEntityTypeConfiguration<PullRequestObservation>
{
    public void Configure(EntityTypeBuilder<PullRequestObservation> b)
    {
        b.ToTable("pull_request_observations", t =>
        {
            t.HasCheckConstraint("ck_pull_request_observations_number", "number > 0");
            t.HasCheckConstraint("ck_pull_request_observations_state", Checks.EnumIn<PullRequestState>("state"));
            t.HasCheckConstraint("ck_pull_request_observations_head", "head_sha " + Checks.Hex);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(256).IsRequired();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.HeadSha).HasMaxLength(64).IsRequired();
        b.Property(x => x.BaseRef).HasMaxLength(255).IsRequired();
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RepositoryId, x.Number }).IsUnique();
    }
}

internal sealed class PipelineObservationConfiguration : IEntityTypeConfiguration<PipelineObservation>
{
    public void Configure(EntityTypeBuilder<PipelineObservation> b)
    {
        b.ToTable("pipeline_observations", t =>
        {
            t.HasCheckConstraint("ck_pipeline_observations_run", "external_run_id > 0 AND attempt >= 1");
            t.HasCheckConstraint("ck_pipeline_observations_status", Checks.EnumIn<PipelineStatus>("status"));
            t.HasCheckConstraint("ck_pipeline_observations_conclusion", Checks.EnumIn<PipelineConclusion>("conclusion"));
            t.HasCheckConstraint("ck_pipeline_observations_head", "head_sha " + Checks.Hex);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Conclusion).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.HeadSha).HasMaxLength(64).IsRequired();
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RepositoryId, x.ExternalRunId, x.Attempt }).IsUnique();
    }
}

internal sealed class SyncJobConfiguration : IEntityTypeConfiguration<SyncJob>
{
    public void Configure(EntityTypeBuilder<SyncJob> b)
    {
        b.ToTable("sync_jobs", t =>
        {
            t.HasCheckConstraint("ck_sync_jobs_state", Checks.EnumIn<SyncJobState>("state"));
            t.HasCheckConstraint("ck_sync_jobs_counters", "attempts >= 0 AND fencing_version >= 0");
            t.HasCheckConstraint("ck_sync_jobs_lease", "(lease_owner IS NULL) = (lease_until IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
        b.Property(x => x.RequestedBy).HasMaxLength(80).IsRequired();
        b.Property(x => x.LeaseOwner).HasMaxLength(100);
        b.Property(x => x.LastErrorCode).HasMaxLength(64);
        b.HasOne<GitHubInstallation>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);

        // Idempotency keys are scoped to the installation.
        b.HasIndex(x => new { x.InstallationId, x.IdempotencyKey }).IsUnique();

        // At most one running job per installation (conflicting executions are serialized).
        b.HasIndex(x => x.InstallationId).IsUnique().HasFilter("state = 'Running'").HasDatabaseName("ux_sync_jobs_one_running");
        b.HasIndex(x => new { x.State, x.NextAttemptAt });
    }
}

internal sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    public void Configure(EntityTypeBuilder<SyncRun> b)
    {
        b.ToTable("sync_runs", t => t.HasCheckConstraint("ck_sync_runs_disposition", "disposition IS NULL OR " + Checks.EnumIn<SyncDisposition>("disposition")));
        b.HasKey(x => x.Id);
        b.Property(x => x.Disposition).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.ErrorCode).HasMaxLength(64);
        b.HasOne<SyncJob>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.JobId, x.StartedAt });
    }
}

internal sealed class SyncInventoryEntryConfiguration : IEntityTypeConfiguration<SyncInventoryEntry>
{
    public void Configure(EntityTypeBuilder<SyncInventoryEntry> b)
    {
        b.ToTable("sync_inventory_entries", t => t.HasCheckConstraint("ck_sync_inventory_entries_access", Checks.EnumIn<AccessState>("observed_access_state")));
        b.HasKey(x => new { x.RunId, x.RepositoryId });
        b.Property(x => x.ObservedAccessState).HasConversion<string>().HasMaxLength(16);
        b.HasOne<SyncRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> b)
    {
        b.ToTable("audit_events", t => t.HasCheckConstraint("ck_audit_events_outcome", Checks.EnumIn<AuditOutcome>("outcome")));
        b.HasKey(x => x.Id);
        b.Property(x => x.Actor).HasMaxLength(80).IsRequired();
        b.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        b.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.CorrelationId).HasMaxLength(64).IsRequired();
        b.Property(x => x.Detail).HasMaxLength(500);

        // No foreign keys: audit history must survive any later change to projects or repositories.
        b.HasIndex(x => x.ProjectId);
        b.HasIndex(x => x.CreatedAt);
    }
}

internal sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> b)
    {
        b.ToTable("system_settings", t => t.HasCheckConstraint("ck_system_settings_key", "key ~ '^[a-z][a-z0-9.-]{1,99}$' AND version >= 1"));
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(100);
        b.Property(x => x.Value).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("outbox_messages", t =>
        {
            t.HasCheckConstraint("ck_outbox_messages_state", Checks.EnumIn<OutboxState>("state"));
            t.HasCheckConstraint("ck_outbox_messages_payload", "jsonb_typeof(payload) = 'object'");
            t.HasCheckConstraint("ck_outbox_messages_attempts", "attempts >= 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        b.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => new { x.State, x.RetryAt });
    }
}
