using System.Text;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// One PostgreSQL schema ("sdm") holding the 38 application tables (16 Phase 1 + 22 Phase 2 governance) plus the framework Identity tables.
/// All identifiers are snake_case.
/// </summary>
public sealed class SdmDbContext(DbContextOptions<SdmDbContext> options) : IdentityDbContext<AppUser, AppRole, Guid>(options)
{
    public const string Schema = "sdm";

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMembership> ProjectMemberships => Set<ProjectMembership>();
    public DbSet<GitHubAccount> GitHubAccounts => Set<GitHubAccount>();
    public DbSet<GitHubInstallation> GitHubInstallations => Set<GitHubInstallation>();
    public DbSet<Repository> Repositories => Set<Repository>();
    public DbSet<ProjectRepository> ProjectRepositories => Set<ProjectRepository>();
    public DbSet<InstallationRepository> InstallationRepositories => Set<InstallationRepository>();
    public DbSet<RepositoryRef> RepositoryRefs => Set<RepositoryRef>();
    public DbSet<PullRequestObservation> PullRequestObservations => Set<PullRequestObservation>();
    public DbSet<PipelineObservation> PipelineObservations => Set<PipelineObservation>();
    public DbSet<SyncJob> SyncJobs => Set<SyncJob>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();
    public DbSet<SyncInventoryEntry> SyncInventoryEntries => Set<SyncInventoryEntry>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<Milestone> Milestones => Set<Milestone>();
    public DbSet<Requirement> Requirements => Set<Requirement>();
    public DbSet<RequirementRevision> RequirementRevisions => Set<RequirementRevision>();
    public DbSet<DevelopmentTask> DevelopmentTasks => Set<DevelopmentTask>();
    public DbSet<TaskDependency> TaskDependencies => Set<TaskDependency>();
    public DbSet<TaskRequirementLink> TaskRequirementLinks => Set<TaskRequirementLink>();
    public DbSet<TaskRepository> TaskRepositories => Set<TaskRepository>();
    public DbSet<ApprovalProposal> ApprovalProposals => Set<ApprovalProposal>();
    public DbSet<ProposalTask> ProposalTasks => Set<ProposalTask>();
    public DbSet<ProposalDecision> ProposalDecisions => Set<ProposalDecision>();
    public DbSet<ExecutionGrant> ExecutionGrants => Set<ExecutionGrant>();
    public DbSet<GrantScopeEntry> GrantScopeEntries => Set<GrantScopeEntry>();
    public DbSet<GrantOperationEntry> GrantOperationEntries => Set<GrantOperationEntry>();
    public DbSet<GrantGate> GrantGates => Set<GrantGate>();
    public DbSet<GrantRevocation> GrantRevocations => Set<GrantRevocation>();
    public DbSet<GovernanceControl> GovernanceControls => Set<GovernanceControl>();
    public DbSet<GovernanceIdempotency> GovernanceIdempotencies => Set<GovernanceIdempotency>();
    public DbSet<GovernancePolicy> GovernancePolicies => Set<GovernancePolicy>();
    public DbSet<PolicyAssignment> PolicyAssignments => Set<PolicyAssignment>();
    public DbSet<ArchitectureDecision> ArchitectureDecisions => Set<ArchitectureDecision>();
    public DbSet<RiskRecord> RiskRecords => Set<RiskRecord>();
    public DbSet<HandoffCheckpoint> HandoffCheckpoints => Set<HandoffCheckpoint>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);
        builder.ApplyConfigurationsFromAssembly(typeof(SdmDbContext).Assembly);
        ApplySnakeCase(builder);
    }

    private static void ApplySnakeCase(ModelBuilder builder)
    {
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table is not null)
            {
                entity.SetTableName(ToSnake(table.StartsWith("AspNet", StringComparison.Ordinal) ? "identity_" + table[6..] : table));
            }

            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnake(property.Name));
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(ToSnake(key.GetName()!));
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                fk.SetConstraintName(ToSnake(fk.GetConstraintName()!));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(ToSnake(index.GetDatabaseName()!));
            }
        }
    }

    internal static string ToSnake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && name[i - 1] != '_' && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
