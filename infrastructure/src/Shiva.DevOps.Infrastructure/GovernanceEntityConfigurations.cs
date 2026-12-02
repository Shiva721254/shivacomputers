using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Phase 2 governance tables (22). Child rows reference parents through composite (project_id, id) keys so a row can
/// never point across projects. Append-only tables are additionally guarded by database triggers in the migration.
/// </summary>
internal static class GovChecks
{
    public const string Code = "~ '^[A-Z][A-Z0-9-]{1,31}$'";
    public const string Sha = "~ '^[0-9a-f]{40}$'";
    public const string Digest = "~ '^[0-9a-f]{64}$'";
    public const string Mode = "IN ('100644', '100755')";

    public static void ProjectKeyed<T>(EntityTypeBuilder<T> b)
        where T : class
    {
        b.HasOne<Project>().WithMany().HasForeignKey("ProjectId").OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MilestoneConfiguration : IEntityTypeConfiguration<Milestone>
{
    public void Configure(EntityTypeBuilder<Milestone> b)
    {
        b.ToTable("milestones", t =>
        {
            t.HasCheckConstraint("ck_milestones_code", "code " + GovChecks.Code);
            t.HasCheckConstraint("ck_milestones_state", Checks.EnumIn<MilestoneState>("state"));
            t.HasCheckConstraint("ck_milestones_version", "version >= 1");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000).IsRequired();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Version).IsConcurrencyToken();
        GovChecks.ProjectKeyed(b);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
    }
}

internal sealed class RequirementConfiguration : IEntityTypeConfiguration<Requirement>
{
    public void Configure(EntityTypeBuilder<Requirement> b)
    {
        b.ToTable("requirements", t => t.HasCheckConstraint("ck_requirements_code", "code " + GovChecks.Code));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<Milestone>().WithMany().HasForeignKey(x => new { x.ProjectId, x.MilestoneId }).HasPrincipalKey(m => new { m.ProjectId, m.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
    }
}

internal sealed class RequirementRevisionConfiguration : IEntityTypeConfiguration<RequirementRevision>
{
    public void Configure(EntityTypeBuilder<RequirementRevision> b)
    {
        b.ToTable("requirement_revisions", t =>
        {
            t.HasCheckConstraint("ck_requirement_revisions_revision", "revision >= 1");
            t.HasCheckConstraint("ck_requirement_revisions_digest", "content_digest " + GovChecks.Digest);
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Body).HasMaxLength(20000).IsRequired();
        b.Property(x => x.AcceptanceCriteria).HasColumnType("text").IsRequired();
        b.Property(x => x.ContentDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<Requirement>().WithMany().HasForeignKey(x => new { x.ProjectId, x.RequirementId }).HasPrincipalKey(r => new { r.ProjectId, r.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RequirementId, x.Revision }).IsUnique();
    }
}

internal sealed class DevelopmentTaskConfiguration : IEntityTypeConfiguration<DevelopmentTask>
{
    public void Configure(EntityTypeBuilder<DevelopmentTask> b)
    {
        b.ToTable("development_tasks", t =>
        {
            t.HasCheckConstraint("ck_development_tasks_code", "code " + GovChecks.Code);
            t.HasCheckConstraint("ck_development_tasks_type", Checks.EnumIn<DevelopmentTaskType>("task_type"));
            t.HasCheckConstraint("ck_development_tasks_state", Checks.EnumIn<DevelopmentTaskState>("state"));
            t.HasCheckConstraint("ck_development_tasks_version", "version >= 1");
            t.HasCheckConstraint("ck_development_tasks_planning_complete",
                "state <> 'PlanningComplete' OR (task_type = 'Planning' AND completion_reference IS NOT NULL AND completed_by IS NOT NULL AND completed_at IS NOT NULL)");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Objective).HasMaxLength(12000).IsRequired();
        b.Property(x => x.TaskType).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.Blocker).HasMaxLength(1000);
        b.Property(x => x.CompletionReference).HasMaxLength(300);
        b.Property(x => x.Version).IsConcurrencyToken();
        GovChecks.ProjectKeyed(b);
        b.HasOne<Milestone>().WithMany().HasForeignKey(x => new { x.ProjectId, x.MilestoneId }).HasPrincipalKey(m => new { m.ProjectId, m.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        b.HasIndex(x => new { x.ProjectId, x.State });
    }
}

internal sealed class TaskDependencyConfiguration : IEntityTypeConfiguration<TaskDependency>
{
    public void Configure(EntityTypeBuilder<TaskDependency> b)
    {
        b.ToTable("task_dependencies", t => t.HasCheckConstraint("ck_task_dependencies_not_self", "task_id <> prerequisite_id"));
        b.HasKey(x => new { x.TaskId, x.PrerequisiteId });
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.PrerequisiteId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.PrerequisiteId);
    }
}

internal sealed class TaskRequirementLinkConfiguration : IEntityTypeConfiguration<TaskRequirementLink>
{
    public void Configure(EntityTypeBuilder<TaskRequirementLink> b)
    {
        b.ToTable("task_requirement_links");
        b.HasKey(x => new { x.TaskId, x.RequirementRevisionId });
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RequirementRevision>().WithMany().HasForeignKey(x => new { x.ProjectId, x.RequirementRevisionId }).HasPrincipalKey(r => new { r.ProjectId, r.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.RequirementRevisionId);
    }
}

internal sealed class TaskRepositoryConfiguration : IEntityTypeConfiguration<TaskRepository>
{
    public void Configure(EntityTypeBuilder<TaskRepository> b)
    {
        b.ToTable("task_repositories", t =>
        {
            t.HasCheckConstraint("ck_task_repositories_commit", "commit_sha " + GovChecks.Sha);
            t.HasCheckConstraint("ck_task_repositories_tree", "tree_sha " + GovChecks.Sha);
            t.HasCheckConstraint("ck_task_repositories_inventory_digest", "inventory_digest " + GovChecks.Digest);
            t.HasCheckConstraint("ck_task_repositories_mode", "provider_mode = 'Synthetic'");
            t.HasCheckConstraint("ck_task_repositories_external_id", "external_repository_id > 0");
        });
        b.HasKey(x => x.Id);
        b.Ignore(x => x.BindingKey);
        b.Property(x => x.Provider).HasMaxLength(16).IsRequired();
        b.Property(x => x.ProviderMode).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.RefName).HasMaxLength(255).IsRequired();
        b.Property(x => x.CommitSha).HasMaxLength(40).IsRequired();
        b.Property(x => x.TreeSha).HasMaxLength(40).IsRequired();
        b.Property(x => x.BaselineInventory).HasColumnType("text").IsRequired();
        b.Property(x => x.InventoryDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<GitHubInstallation>().WithMany().HasForeignKey(x => x.InstallationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TaskId, x.RepositoryId, x.RefName }).IsUnique();
    }
}

internal sealed class ApprovalProposalConfiguration : IEntityTypeConfiguration<ApprovalProposal>
{
    public void Configure(EntityTypeBuilder<ApprovalProposal> b)
    {
        b.ToTable("approval_proposals", t =>
        {
            t.HasCheckConstraint("ck_approval_proposals_code", "proposal_code " + GovChecks.Code);
            t.HasCheckConstraint("ck_approval_proposals_digest", "proposal_digest " + GovChecks.Digest);
            t.HasCheckConstraint("ck_approval_proposals_schema", "document_schema = 1");
            t.HasCheckConstraint("ck_approval_proposals_expiry", "expires_at > submitted_at AND expires_at <= submitted_at + interval '7 days'");
            t.HasCheckConstraint("ck_approval_proposals_size", "octet_length(canonical_document) <= 1048576");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.ProposalCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.CanonicalDocument).HasColumnType("text").IsRequired();
        b.Property(x => x.ProposalDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.SubmittedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.ProposalCode }).IsUnique();
        b.HasIndex(x => x.ProposalDigest).IsUnique();
    }
}

internal sealed class ProposalTaskConfiguration : IEntityTypeConfiguration<ProposalTask>
{
    public void Configure(EntityTypeBuilder<ProposalTask> b)
    {
        b.ToTable("proposal_tasks", t => t.HasCheckConstraint("ck_proposal_tasks_version", "task_version >= 1"));
        b.HasKey(x => new { x.ProposalId, x.TaskId });
        GovChecks.ProjectKeyed(b);
        b.HasOne<ApprovalProposal>().WithMany().HasForeignKey(x => new { x.ProjectId, x.ProposalId }).HasPrincipalKey(p => new { p.ProjectId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.TaskId);
    }
}

internal sealed class ProposalDecisionConfiguration : IEntityTypeConfiguration<ProposalDecision>
{
    public void Configure(EntityTypeBuilder<ProposalDecision> b)
    {
        b.ToTable("proposal_decisions", t =>
        {
            t.HasCheckConstraint("ck_proposal_decisions_kind", Checks.EnumIn<ProposalDecisionKind>("decision"));
            t.HasCheckConstraint("ck_proposal_decisions_digest", "proposal_digest " + GovChecks.Digest);
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.ProposalDigest).HasMaxLength(64).IsRequired();
        b.Property(x => x.Decision).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ApprovalProposal>().WithMany().HasForeignKey(x => new { x.ProjectId, x.ProposalId }).HasPrincipalKey(p => new { p.ProjectId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ProposalId).IsUnique();   // exactly one terminal decision per proposal
    }
}

internal sealed class ExecutionGrantConfiguration : IEntityTypeConfiguration<ExecutionGrant>
{
    public void Configure(EntityTypeBuilder<ExecutionGrant> b)
    {
        b.ToTable("execution_grants", t =>
        {
            t.HasCheckConstraint("ck_execution_grants_digest", "grant_digest " + GovChecks.Digest);
            t.HasCheckConstraint("ck_execution_grants_proposal_digest", "proposal_digest " + GovChecks.Digest);
            t.HasCheckConstraint("ck_execution_grants_expiry", "expires_at > approved_at AND expires_at <= approved_at + interval '7 days'");
            t.HasCheckConstraint("ck_execution_grants_epochs", "global_epoch >= 1 AND project_epoch >= 1");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.ProposalDigest).HasMaxLength(64).IsRequired();
        b.Property(x => x.GrantDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ApprovalProposal>().WithMany().HasForeignKey(x => new { x.ProjectId, x.ProposalId }).HasPrincipalKey(p => new { p.ProjectId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProposalDecision>().WithMany().HasForeignKey(x => new { x.ProjectId, x.DecisionId }).HasPrincipalKey(d => new { d.ProjectId, d.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ProposalId).IsUnique();
        b.HasIndex(x => x.DecisionId).IsUnique();
        b.HasIndex(x => x.GrantDigest).IsUnique();
    }
}

internal sealed class GrantScopeEntryConfiguration : IEntityTypeConfiguration<GrantScopeEntry>
{
    public void Configure(EntityTypeBuilder<GrantScopeEntry> b)
    {
        b.ToTable("grant_scope_entries", t =>
        {
            t.HasCheckConstraint("ck_grant_scope_entries_kind", Checks.EnumIn<ChangeKind>("change_kind"));
            t.HasCheckConstraint("ck_grant_scope_entries_blob", "expected_blob IS NULL OR expected_blob " + GovChecks.Sha);
            t.HasCheckConstraint("ck_grant_scope_entries_expected_mode", "expected_mode IS NULL OR expected_mode " + GovChecks.Mode);
            t.HasCheckConstraint("ck_grant_scope_entries_allowed_mode", "allowed_mode IS NULL OR allowed_mode " + GovChecks.Mode);
            t.HasCheckConstraint("ck_grant_scope_entries_shape",
                "(change_kind = 'Create' AND expected_blob IS NULL AND expected_mode IS NULL AND allowed_mode IS NOT NULL) OR " +
                "(change_kind = 'Modify' AND expected_blob IS NOT NULL AND expected_mode IS NOT NULL AND allowed_mode = expected_mode) OR " +
                "(change_kind = 'Delete' AND expected_blob IS NOT NULL AND expected_mode IS NOT NULL AND allowed_mode IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.BindingKey).HasMaxLength(300).IsRequired();
        b.Property(x => x.Path).HasMaxLength(1024).IsRequired();
        b.Property(x => x.ChangeKind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.ExpectedBlob).HasMaxLength(40);
        b.Property(x => x.ExpectedMode).HasMaxLength(6);
        b.Property(x => x.AllowedMode).HasMaxLength(6);
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GrantId, x.BindingKey, x.Path }).IsUnique();
    }
}

internal sealed class GrantOperationEntryConfiguration : IEntityTypeConfiguration<GrantOperationEntry>
{
    public void Configure(EntityTypeBuilder<GrantOperationEntry> b)
    {
        b.ToTable("grant_operations", t => t.HasCheckConstraint("ck_grant_operations_operation", Checks.EnumIn<GovernanceOperation>("operation")));
        b.HasKey(x => x.Id);
        b.Property(x => x.Operation).HasConversion<string>().HasMaxLength(24);
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GrantId, x.Operation }).IsUnique();
    }
}

internal sealed class GrantGateConfiguration : IEntityTypeConfiguration<GrantGate>
{
    public void Configure(EntityTypeBuilder<GrantGate> b)
    {
        b.ToTable("grant_gates", t =>
        {
            t.HasCheckConstraint("ck_grant_gates_operation", Checks.EnumIn<GovernanceOperation>("operation"));
            t.HasCheckConstraint("ck_grant_gates_kind", Checks.EnumIn<GateKind>("gate_kind"));
            t.HasCheckConstraint("ck_grant_gates_code", "gate_code ~ '^[A-Z][A-Z0-9_]{1,63}$'");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.GateCode).HasMaxLength(64).IsRequired();
        b.Property(x => x.Operation).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.GateKind).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GrantId, x.Operation, x.GateCode }).IsUnique();
    }
}

internal sealed class GrantRevocationConfiguration : IEntityTypeConfiguration<GrantRevocation>
{
    public void Configure(EntityTypeBuilder<GrantRevocation> b)
    {
        b.ToTable("grant_revocations", t =>
        {
            t.HasCheckConstraint("ck_grant_revocations_kind", Checks.EnumIn<RevocationKind>("kind"));
            t.HasCheckConstraint("ck_grant_revocations_actor", "(kind = 'OwnerRevoked') = (revoked_by IS NOT NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RevokedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.GrantId).IsUnique();   // one irreversible revocation per grant
    }
}

internal sealed class GovernanceControlConfiguration : IEntityTypeConfiguration<GovernanceControl>
{
    public void Configure(EntityTypeBuilder<GovernanceControl> b)
    {
        b.ToTable("governance_controls", t =>
        {
            t.HasCheckConstraint("ck_governance_controls_scope", "(scope_key = 'global' AND project_id IS NULL) OR (scope_key = 'project:' || project_id::text)");
            t.HasCheckConstraint("ck_governance_controls_epoch", "epoch >= 1 AND version >= 1");
        });
        b.HasKey(x => x.ScopeKey);
        b.Property(x => x.ScopeKey).HasMaxLength(64);
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ProjectId).IsUnique();
    }
}

internal sealed class GovernanceIdempotencyConfiguration : IEntityTypeConfiguration<GovernanceIdempotency>
{
    public void Configure(EntityTypeBuilder<GovernanceIdempotency> b)
    {
        b.ToTable("governance_idempotency", t =>
        {
            t.HasCheckConstraint("ck_governance_idempotency_digest", "request_digest " + GovChecks.Digest);
            t.HasCheckConstraint("ck_governance_idempotency_status", "response_status BETWEEN 200 AND 299");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.RouteKey).HasMaxLength(200).IsRequired();
        b.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
        b.Property(x => x.RequestDigest).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.ActorId, x.RouteKey, x.IdempotencyKey }).IsUnique();
        b.HasIndex(x => new { x.ActorId, x.CreatedAt });
    }
}

internal sealed class GovernancePolicyConfiguration : IEntityTypeConfiguration<GovernancePolicy>
{
    public void Configure(EntityTypeBuilder<GovernancePolicy> b)
    {
        b.ToTable("governance_policies", t =>
        {
            t.HasCheckConstraint("ck_governance_policies_code", "code " + GovChecks.Code);
            t.HasCheckConstraint("ck_governance_policies_revision", "revision >= 1");
            t.HasCheckConstraint("ck_governance_policies_digest", "profile_digest " + GovChecks.Digest);
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Ignore(x => x.ParsedProfile);
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Profile).HasColumnType("text").IsRequired();
        b.Property(x => x.ProfileDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasIndex(x => new { x.ProjectId, x.Code, x.Revision }).IsUnique();
    }
}

internal sealed class PolicyAssignmentConfiguration : IEntityTypeConfiguration<PolicyAssignment>
{
    public void Configure(EntityTypeBuilder<PolicyAssignment> b)
    {
        b.ToTable("policy_assignments", t =>
        {
            t.HasCheckConstraint("ck_policy_assignments_sequence", "sequence >= 1");
            t.HasCheckConstraint("ck_policy_assignments_scope", "(scope_key = 'project' AND repository_id IS NULL) OR (scope_key = 'repo:' || repository_id::text)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.ScopeKey).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<GovernancePolicy>().WithMany().HasForeignKey(x => new { x.ProjectId, x.PolicyId }).HasPrincipalKey(p => new { p.ProjectId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.ScopeKey, x.Sequence }).IsUnique();
    }
}

internal sealed class ArchitectureDecisionConfiguration : IEntityTypeConfiguration<ArchitectureDecision>
{
    public void Configure(EntityTypeBuilder<ArchitectureDecision> b)
    {
        b.ToTable("architecture_decisions", t =>
        {
            t.HasCheckConstraint("ck_architecture_decisions_code", "code " + GovChecks.Code);
            t.HasCheckConstraint("ck_architecture_decisions_revision", "revision >= 1");
            t.HasCheckConstraint("ck_architecture_decisions_supersession", "(revision = 1) = (supersedes_id IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.ProjectId, x.Id });
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Context).HasMaxLength(12000).IsRequired();
        b.Property(x => x.Decision).HasMaxLength(12000).IsRequired();
        b.Property(x => x.Consequences).HasMaxLength(12000).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ArchitectureDecision>().WithMany().HasForeignKey(x => new { x.ProjectId, x.SupersedesId }).HasPrincipalKey(a => new { a.ProjectId, a.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.Code, x.Revision }).IsUnique();
        b.HasIndex(x => x.SupersedesId).IsUnique();   // a revision is superseded at most once: a linear chain
    }
}

internal sealed class RiskRecordConfiguration : IEntityTypeConfiguration<RiskRecord>
{
    public void Configure(EntityTypeBuilder<RiskRecord> b)
    {
        b.ToTable("risk_records", t =>
        {
            t.HasCheckConstraint("ck_risk_records_code", "code " + GovChecks.Code);
            t.HasCheckConstraint("ck_risk_records_state", Checks.EnumIn<RiskState>("state"));
            t.HasCheckConstraint("ck_risk_records_scale", "likelihood BETWEEN 1 AND 5 AND impact BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_risk_records_disposition", "state NOT IN ('Accepted', 'Closed') OR disposition_reason IS NOT NULL");
            t.HasCheckConstraint("ck_risk_records_version", "version >= 1");
        });
        b.HasKey(x => x.Id);
        b.Ignore(x => x.Score);
        b.Property(x => x.Code).HasMaxLength(32).IsRequired();
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000).IsRequired();
        b.Property(x => x.Treatment).HasMaxLength(4000).IsRequired();
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.DispositionReason).HasMaxLength(1000);
        b.Property(x => x.Version).IsConcurrencyToken();
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
    }
}

internal sealed class HandoffCheckpointConfiguration : IEntityTypeConfiguration<HandoffCheckpoint>
{
    public void Configure(EntityTypeBuilder<HandoffCheckpoint> b)
    {
        b.ToTable("handoff_checkpoints", t => t.HasCheckConstraint("ck_handoff_checkpoints_digest", "snapshot_digest " + GovChecks.Digest));
        b.HasKey(x => x.Id);
        b.Property(x => x.Summary).HasMaxLength(12000).IsRequired();
        b.Property(x => x.NextAction).HasMaxLength(4000).IsRequired();
        b.Property(x => x.EvidenceReferences).HasColumnType("text").IsRequired();
        b.Property(x => x.SnapshotDigest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ProjectId, x.GrantId });
    }
}

/// <summary>SDM-P03-F01. Mutable state row (no DELETE/TRUNCATE for the runtime role); every transition is audited.</summary>
internal sealed class ExecutionRequestConfiguration : IEntityTypeConfiguration<ExecutionRequest>
{
    public void Configure(EntityTypeBuilder<ExecutionRequest> b)
    {
        b.ToTable("execution_requests", t =>
        {
            t.HasCheckConstraint("ck_execution_requests_state", Checks.EnumIn<ExecutionState>("state"));
            t.HasCheckConstraint("ck_execution_requests_operation", "operation IN ('LocalImplement', 'LocalVerify')");
            t.HasCheckConstraint("ck_execution_requests_finished", "(state IN ('Admitted', 'Running')) = (finished_at IS NULL)");
            t.HasCheckConstraint("ck_execution_requests_version", "version >= 1");
            t.HasCheckConstraint("ck_execution_requests_lease", "(state = 'Running') = (lease_owner IS NOT NULL AND lease_expires_at IS NOT NULL)");
        });
        b.HasKey(x => x.Id);
        b.Ignore(x => x.IsActive);
        b.Property(x => x.Operation).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.BindingKey).HasMaxLength(200).IsRequired();
        b.Property(x => x.TargetRef).HasMaxLength(255).IsRequired();
        b.Property(x => x.EvaluationReasons).HasMaxLength(2000).IsRequired();
        b.Property(x => x.FinishReason).HasMaxLength(500);
        b.Property(x => x.LeaseOwner).HasMaxLength(100);
        b.Property(x => x.Version).IsConcurrencyToken();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionGrant>().WithMany().HasForeignKey(x => new { x.ProjectId, x.GrantId }).HasPrincipalKey(g => new { g.ProjectId, g.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => new { x.ProjectId, x.TaskId }).HasPrincipalKey(t => new { t.ProjectId, t.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RequestedBy).OnDelete(DeleteBehavior.Restrict);
        // At most one active execution per task, enforced by the database as well as by the service.
        b.HasIndex(x => x.TaskId).IsUnique().HasFilter("state IN ('Admitted', 'Running')").HasDatabaseName("ux_execution_requests_one_active_per_task");
        b.HasIndex(x => new { x.ProjectId, x.State });
    }
}

internal sealed class ExecutionCandidateConfiguration : IEntityTypeConfiguration<ExecutionCandidate>
{
    public void Configure(EntityTypeBuilder<ExecutionCandidate> b)
    {
        b.ToTable("execution_candidates", t =>
        {
            t.HasCheckConstraint("ck_execution_candidates_digest", "digest ~ '^[0-9a-f]{64}$' AND patch_sha256 ~ '^[0-9a-f]{64}$'");
            t.HasCheckConstraint("ck_execution_candidates_fence", "fence >= 1");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.BaselineCommit).HasMaxLength(40).IsRequired();
        b.Property(x => x.BaselineTree).HasMaxLength(40).IsRequired();
        b.Property(x => x.Patch).IsRequired();
        b.Property(x => x.PatchSha256).HasMaxLength(64).IsRequired();
        b.Property(x => x.Document).IsRequired();
        b.Property(x => x.Digest).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionRequest>().WithOne().HasForeignKey<ExecutionCandidate>(x => x.ExecutionId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ExecutionId).IsUnique();
        b.HasIndex(x => x.Digest).IsUnique();
    }
}

internal sealed class CandidateReviewConfiguration : IEntityTypeConfiguration<CandidateReview>
{
    public void Configure(EntityTypeBuilder<CandidateReview> b)
    {
        b.ToTable("candidate_reviews", t =>
        {
            t.HasCheckConstraint("ck_candidate_reviews_verdict", Checks.EnumIn<ReviewVerdict>("verdict"));
            t.HasCheckConstraint("ck_candidate_reviews_notes", "verdict <> 'ChangesRequested' OR notes IS NOT NULL");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Verdict).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CandidateDigest).HasMaxLength(64).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(CandidateReview.MaxNotes);
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionCandidate>().WithMany().HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CandidateId, x.ReviewerId }).IsUnique();
        b.HasIndex(x => x.ExecutionId);
    }
}

internal sealed class IntegrationDecisionConfiguration : IEntityTypeConfiguration<IntegrationDecision>
{
    public void Configure(EntityTypeBuilder<IntegrationDecision> b)
    {
        b.ToTable("integration_decisions", t =>
        {
            t.HasCheckConstraint("ck_integration_decisions_outcome", Checks.EnumIn<IntegrationOutcome>("outcome"));
            t.HasCheckConstraint("ck_integration_decisions_reason", "outcome <> 'Reject' OR reason IS NOT NULL");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.CandidateDigest).HasMaxLength(64).IsRequired();
        b.Property(x => x.BundleSha256).HasMaxLength(64).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(2000);
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionCandidate>().WithOne().HasForeignKey<IntegrationDecision>(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.DecidedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.CandidateId).IsUnique();
        b.HasIndex(x => x.ExecutionId);
    }
}

internal sealed class PreparedPatchConfiguration : IEntityTypeConfiguration<PreparedPatch>
{
    public void Configure(EntityTypeBuilder<PreparedPatch> b)
    {
        b.ToTable("prepared_patches", t => t.HasCheckConstraint("ck_prepared_patches_sha", "sha256 ~ '^[0-9a-f]{64}$'"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Patch).IsRequired();
        b.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        GovChecks.ProjectKeyed(b);
        b.HasOne<DevelopmentTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UploadedBy).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TaskId, x.UploadedAt });
    }
}

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> b)
    {
        b.ToTable("deliveries", t =>
        {
            t.HasCheckConstraint("ck_deliveries_state", Checks.EnumIn<DeliveryState>("state"));
            t.HasCheckConstraint("ck_deliveries_pushed", "state NOT IN ('Pushed', 'Delivered') OR commit_sha IS NOT NULL");
            t.HasCheckConstraint("ck_deliveries_delivered", "state <> 'Delivered' OR pull_request_number IS NOT NULL");
            t.HasCheckConstraint("ck_deliveries_target", "target_ref NOT IN ('main', 'master') AND target_ref NOT LIKE 'release/%'");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.CandidateDigest).HasMaxLength(64).IsRequired();
        b.Property(x => x.TargetRef).HasMaxLength(255).IsRequired();
        b.Property(x => x.BaseRef).HasMaxLength(255).IsRequired();
        b.Property(x => x.CommitSha).HasMaxLength(40);
        b.Property(x => x.PullRequestUrl).HasMaxLength(500);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Property(x => x.LeaseOwner).HasMaxLength(100);
        GovChecks.ProjectKeyed(b);
        b.HasOne<ExecutionCandidate>().WithOne().HasForeignKey<Delivery>(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.CandidateId).IsUnique();
        b.HasIndex(x => x.ExecutionId).IsUnique();
        b.HasIndex(x => new { x.State, x.NextAttemptAt });
    }
}
