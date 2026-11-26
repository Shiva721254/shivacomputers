using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GovernanceFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "approval_proposals",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    document_schema = table.Column<int>(type: "integer", nullable: false),
                    canonical_document = table.Column<string>(type: "text", nullable: false),
                    proposal_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_proposals", x => x.id);
                    table.UniqueConstraint("ak_approval_proposals_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_approval_proposals_code", "proposal_code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_approval_proposals_digest", "proposal_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_approval_proposals_expiry", "expires_at > submitted_at AND expires_at <= submitted_at + interval '7 days'");
                    table.CheckConstraint("ck_approval_proposals_schema", "document_schema = 1");
                    table.CheckConstraint("ck_approval_proposals_size", "octet_length(canonical_document) <= 1048576");
                    table.ForeignKey(
                        name: "fk_approval_proposals_asp_net_users_submitted_by",
                        column: x => x.submitted_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_approval_proposals_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "architecture_decisions",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    context = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    decision = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    consequences = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_architecture_decisions", x => x.id);
                    table.UniqueConstraint("ak_architecture_decisions_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_architecture_decisions_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_architecture_decisions_revision", "revision >= 1");
                    table.CheckConstraint("ck_architecture_decisions_supersession", "(revision = 1) = (supersedes_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_architecture_decisions_architecture_decisions_project_id_su~",
                        columns: x => new { x.project_id, x.supersedes_id },
                        principalSchema: "sdm",
                        principalTable: "architecture_decisions",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_architecture_decisions_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "governance_controls",
                schema: "sdm",
                columns: table => new
                {
                    scope_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_stopped = table.Column<bool>(type: "boolean", nullable: false),
                    epoch = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_governance_controls", x => x.scope_key);
                    table.CheckConstraint("ck_governance_controls_epoch", "epoch >= 1 AND version >= 1");
                    table.CheckConstraint("ck_governance_controls_scope", "(scope_key = 'global' AND project_id IS NULL) OR (scope_key = 'project:' || project_id::text)");
                    table.ForeignKey(
                        name: "fk_governance_controls_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "governance_idempotency",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    route_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    request_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    response_status = table.Column<int>(type: "integer", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_governance_idempotency", x => x.id);
                    table.CheckConstraint("ck_governance_idempotency_digest", "request_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_governance_idempotency_status", "response_status BETWEEN 200 AND 299");
                });

            migrationBuilder.CreateTable(
                name: "governance_policies",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    profile = table.Column<string>(type: "text", nullable: false),
                    profile_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_governance_policies", x => x.id);
                    table.UniqueConstraint("ak_governance_policies_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_governance_policies_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_governance_policies_digest", "profile_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_governance_policies_revision", "revision >= 1");
                    table.ForeignKey(
                        name: "fk_governance_policies_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "milestones",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_milestones", x => x.id);
                    table.UniqueConstraint("ak_milestones_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_milestones_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_milestones_state", "state IN ('Draft', 'Active', 'Closed', 'Cancelled')");
                    table.CheckConstraint("ck_milestones_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_milestones_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_decisions",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proposal_decisions", x => x.id);
                    table.UniqueConstraint("ak_proposal_decisions_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_proposal_decisions_digest", "proposal_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_proposal_decisions_kind", "decision IN ('Approved', 'Rejected', 'Withdrawn')");
                    table.ForeignKey(
                        name: "fk_proposal_decisions_approval_proposals_project_id_proposal_id",
                        columns: x => new { x.project_id, x.proposal_id },
                        principalSchema: "sdm",
                        principalTable: "approval_proposals",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_decisions_asp_net_users_decided_by",
                        column: x => x.decided_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_decisions_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "policy_assignments",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scope_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_by = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_assignments", x => x.id);
                    table.CheckConstraint("ck_policy_assignments_scope", "(scope_key = 'project' AND repository_id IS NULL) OR (scope_key = 'repo:' || repository_id::text)");
                    table.CheckConstraint("ck_policy_assignments_sequence", "sequence >= 1");
                    table.ForeignKey(
                        name: "fk_policy_assignments_governance_policies_project_id_policy_id",
                        columns: x => new { x.project_id, x.policy_id },
                        principalSchema: "sdm",
                        principalTable: "governance_policies",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_policy_assignments_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_policy_assignments_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "development_tasks",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    milestone_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    objective = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    task_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    state = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    blocker = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    completion_reference = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    completed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_development_tasks", x => x.id);
                    table.UniqueConstraint("ak_development_tasks_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_development_tasks_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_development_tasks_planning_complete", "state <> 'PlanningComplete' OR (task_type = 'Planning' AND completion_reference IS NOT NULL AND completed_by IS NOT NULL AND completed_at IS NOT NULL)");
                    table.CheckConstraint("ck_development_tasks_state", "state IN ('Draft', 'Ready', 'Blocked', 'Cancelled', 'PlanningComplete')");
                    table.CheckConstraint("ck_development_tasks_type", "task_type IN ('Planning', 'Execution')");
                    table.CheckConstraint("ck_development_tasks_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_development_tasks_milestones_project_id_milestone_id",
                        columns: x => new { x.project_id, x.milestone_id },
                        principalSchema: "sdm",
                        principalTable: "milestones",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_development_tasks_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "requirements",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    milestone_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requirements", x => x.id);
                    table.UniqueConstraint("ak_requirements_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_requirements_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.ForeignKey(
                        name: "fk_requirements_milestones_project_id_milestone_id",
                        columns: x => new { x.project_id, x.milestone_id },
                        principalSchema: "sdm",
                        principalTable: "milestones",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_requirements_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "execution_grants",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    global_epoch = table.Column<long>(type: "bigint", nullable: false),
                    project_epoch = table.Column<long>(type: "bigint", nullable: false),
                    grant_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_execution_grants", x => x.id);
                    table.UniqueConstraint("ak_execution_grants_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_execution_grants_digest", "grant_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_execution_grants_epochs", "global_epoch >= 1 AND project_epoch >= 1");
                    table.CheckConstraint("ck_execution_grants_expiry", "expires_at > approved_at AND expires_at <= approved_at + interval '7 days'");
                    table.CheckConstraint("ck_execution_grants_proposal_digest", "proposal_digest ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_execution_grants_approval_proposals_project_id_proposal_id",
                        columns: x => new { x.project_id, x.proposal_id },
                        principalSchema: "sdm",
                        principalTable: "approval_proposals",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_grants_asp_net_users_approved_by",
                        column: x => x.approved_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_grants_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_grants_proposal_decisions_project_id_decision_id",
                        columns: x => new { x.project_id, x.decision_id },
                        principalSchema: "sdm",
                        principalTable: "proposal_decisions",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_tasks",
                schema: "sdm",
                columns: table => new
                {
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_proposal_tasks", x => new { x.proposal_id, x.task_id });
                    table.CheckConstraint("ck_proposal_tasks_version", "task_version >= 1");
                    table.ForeignKey(
                        name: "fk_proposal_tasks_approval_proposals_project_id_proposal_id",
                        columns: x => new { x.project_id, x.proposal_id },
                        principalSchema: "sdm",
                        principalTable: "approval_proposals",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_tasks_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_proposal_tasks_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "risk_records",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    likelihood = table.Column<int>(type: "integer", nullable: false),
                    impact = table.Column<int>(type: "integer", nullable: false),
                    treatment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    disposition_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_risk_records", x => x.id);
                    table.CheckConstraint("ck_risk_records_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_risk_records_disposition", "state NOT IN ('Accepted', 'Closed') OR disposition_reason IS NOT NULL");
                    table.CheckConstraint("ck_risk_records_scale", "likelihood BETWEEN 1 AND 5 AND impact BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_risk_records_state", "state IN ('Open', 'Mitigating', 'Accepted', 'Closed')");
                    table.CheckConstraint("ck_risk_records_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_risk_records_asp_net_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_risk_records_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_risk_records_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_dependencies",
                schema: "sdm",
                columns: table => new
                {
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prerequisite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_dependencies", x => new { x.task_id, x.prerequisite_id });
                    table.CheckConstraint("ck_task_dependencies_not_self", "task_id <> prerequisite_id");
                    table.ForeignKey(
                        name: "fk_task_dependencies_development_tasks_project_id_prerequisite~",
                        columns: x => new { x.project_id, x.prerequisite_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_dependencies_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_dependencies_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_repositories",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_repository_id = table.Column<long>(type: "bigint", nullable: false),
                    provider_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ref_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    commit_sha = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tree_sha = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    baseline_inventory = table.Column<string>(type: "text", nullable: false),
                    inventory_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_repositories", x => x.id);
                    table.CheckConstraint("ck_task_repositories_commit", "commit_sha ~ '^[0-9a-f]{40}$'");
                    table.CheckConstraint("ck_task_repositories_external_id", "external_repository_id > 0");
                    table.CheckConstraint("ck_task_repositories_inventory_digest", "inventory_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_task_repositories_mode", "provider_mode = 'Synthetic'");
                    table.CheckConstraint("ck_task_repositories_tree", "tree_sha ~ '^[0-9a-f]{40}$'");
                    table.ForeignKey(
                        name: "fk_task_repositories_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_repositories_github_installations_installation_id",
                        column: x => x.installation_id,
                        principalSchema: "sdm",
                        principalTable: "github_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_repositories_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_repositories_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "requirement_revisions",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requirement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    acceptance_criteria = table.Column<string>(type: "text", nullable: false),
                    content_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requirement_revisions", x => x.id);
                    table.UniqueConstraint("ak_requirement_revisions_project_id_id", x => new { x.project_id, x.id });
                    table.CheckConstraint("ck_requirement_revisions_digest", "content_digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_requirement_revisions_revision", "revision >= 1");
                    table.ForeignKey(
                        name: "fk_requirement_revisions_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_requirement_revisions_requirements_project_id_requirement_id",
                        columns: x => new { x.project_id, x.requirement_id },
                        principalSchema: "sdm",
                        principalTable: "requirements",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grant_gates",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gate_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    operation = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    gate_kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grant_gates", x => x.id);
                    table.CheckConstraint("ck_grant_gates_code", "gate_code ~ '^[A-Z][A-Z0-9_]{1,63}$'");
                    table.CheckConstraint("ck_grant_gates_kind", "gate_kind IN ('Intrinsic', 'IndependentEvidence')");
                    table.CheckConstraint("ck_grant_gates_operation", "operation IN ('PlanAssignment', 'LocalImplement', 'LocalVerify', 'FeaturePublish', 'DevelopIntegrate')");
                    table.ForeignKey(
                        name: "fk_grant_gates_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_grant_gates_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grant_operations",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grant_operations", x => x.id);
                    table.CheckConstraint("ck_grant_operations_operation", "operation IN ('PlanAssignment', 'LocalImplement', 'LocalVerify', 'FeaturePublish', 'DevelopIntegrate')");
                    table.ForeignKey(
                        name: "fk_grant_operations_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_grant_operations_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grant_revocations",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grant_revocations", x => x.id);
                    table.CheckConstraint("ck_grant_revocations_actor", "(kind = 'OwnerRevoked') = (revoked_by IS NOT NULL)");
                    table.CheckConstraint("ck_grant_revocations_kind", "kind IN ('OwnerRevoked', 'MaterialDrift')");
                    table.ForeignKey(
                        name: "fk_grant_revocations_asp_net_users_revoked_by",
                        column: x => x.revoked_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_grant_revocations_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_grant_revocations_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grant_scope_entries",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    binding_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    path = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    change_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    expected_blob = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    expected_mode = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    allowed_mode = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grant_scope_entries", x => x.id);
                    table.CheckConstraint("ck_grant_scope_entries_allowed_mode", "allowed_mode IS NULL OR allowed_mode IN ('100644', '100755')");
                    table.CheckConstraint("ck_grant_scope_entries_blob", "expected_blob IS NULL OR expected_blob ~ '^[0-9a-f]{40}$'");
                    table.CheckConstraint("ck_grant_scope_entries_expected_mode", "expected_mode IS NULL OR expected_mode IN ('100644', '100755')");
                    table.CheckConstraint("ck_grant_scope_entries_kind", "change_kind IN ('Create', 'Modify', 'Delete')");
                    table.CheckConstraint("ck_grant_scope_entries_shape", "(change_kind = 'Create' AND expected_blob IS NULL AND expected_mode IS NULL AND allowed_mode IS NOT NULL) OR (change_kind = 'Modify' AND expected_blob IS NOT NULL AND expected_mode IS NOT NULL AND allowed_mode = expected_mode) OR (change_kind = 'Delete' AND expected_blob IS NOT NULL AND expected_mode IS NOT NULL AND allowed_mode IS NULL)");
                    table.ForeignKey(
                        name: "fk_grant_scope_entries_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_grant_scope_entries_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "handoff_checkpoints",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: true),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    summary = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                    next_action = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    evidence_references = table.Column<string>(type: "text", nullable: false),
                    snapshot_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_handoff_checkpoints", x => x.id);
                    table.CheckConstraint("ck_handoff_checkpoints_digest", "snapshot_digest ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_handoff_checkpoints_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_handoff_checkpoints_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_handoff_checkpoints_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_requirement_links",
                schema: "sdm",
                columns: table => new
                {
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requirement_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_requirement_links", x => new { x.task_id, x.requirement_revision_id });
                    table.ForeignKey(
                        name: "fk_task_requirement_links_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_requirement_links_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_requirement_links_requirement_revisions_project_id_req~",
                        columns: x => new { x.project_id, x.requirement_revision_id },
                        principalSchema: "sdm",
                        principalTable: "requirement_revisions",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_approval_proposals_project_id_proposal_code",
                schema: "sdm",
                table: "approval_proposals",
                columns: new[] { "project_id", "proposal_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_approval_proposals_proposal_digest",
                schema: "sdm",
                table: "approval_proposals",
                column: "proposal_digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_approval_proposals_submitted_by",
                schema: "sdm",
                table: "approval_proposals",
                column: "submitted_by");

            migrationBuilder.CreateIndex(
                name: "ix_architecture_decisions_project_id_code_revision",
                schema: "sdm",
                table: "architecture_decisions",
                columns: new[] { "project_id", "code", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_architecture_decisions_project_id_supersedes_id",
                schema: "sdm",
                table: "architecture_decisions",
                columns: new[] { "project_id", "supersedes_id" });

            migrationBuilder.CreateIndex(
                name: "ix_architecture_decisions_supersedes_id",
                schema: "sdm",
                table: "architecture_decisions",
                column: "supersedes_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_development_tasks_project_id_code",
                schema: "sdm",
                table: "development_tasks",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_development_tasks_project_id_milestone_id",
                schema: "sdm",
                table: "development_tasks",
                columns: new[] { "project_id", "milestone_id" });

            migrationBuilder.CreateIndex(
                name: "ix_development_tasks_project_id_state",
                schema: "sdm",
                table: "development_tasks",
                columns: new[] { "project_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_approved_by",
                schema: "sdm",
                table: "execution_grants",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_decision_id",
                schema: "sdm",
                table: "execution_grants",
                column: "decision_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_grant_digest",
                schema: "sdm",
                table: "execution_grants",
                column: "grant_digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_project_id_decision_id",
                schema: "sdm",
                table: "execution_grants",
                columns: new[] { "project_id", "decision_id" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_project_id_proposal_id",
                schema: "sdm",
                table: "execution_grants",
                columns: new[] { "project_id", "proposal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_grants_proposal_id",
                schema: "sdm",
                table: "execution_grants",
                column: "proposal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_governance_controls_project_id",
                schema: "sdm",
                table: "governance_controls",
                column: "project_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_governance_idempotency_actor_id_created_at",
                schema: "sdm",
                table: "governance_idempotency",
                columns: new[] { "actor_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_governance_idempotency_actor_id_route_key_idempotency_key",
                schema: "sdm",
                table: "governance_idempotency",
                columns: new[] { "actor_id", "route_key", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_governance_policies_project_id_code_revision",
                schema: "sdm",
                table: "governance_policies",
                columns: new[] { "project_id", "code", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grant_gates_grant_id_operation_gate_code",
                schema: "sdm",
                table: "grant_gates",
                columns: new[] { "grant_id", "operation", "gate_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grant_gates_project_id_grant_id",
                schema: "sdm",
                table: "grant_gates",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_grant_operations_grant_id_operation",
                schema: "sdm",
                table: "grant_operations",
                columns: new[] { "grant_id", "operation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grant_operations_project_id_grant_id",
                schema: "sdm",
                table: "grant_operations",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_grant_revocations_grant_id",
                schema: "sdm",
                table: "grant_revocations",
                column: "grant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grant_revocations_project_id_grant_id",
                schema: "sdm",
                table: "grant_revocations",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_grant_revocations_revoked_by",
                schema: "sdm",
                table: "grant_revocations",
                column: "revoked_by");

            migrationBuilder.CreateIndex(
                name: "ix_grant_scope_entries_grant_id_binding_key_path",
                schema: "sdm",
                table: "grant_scope_entries",
                columns: new[] { "grant_id", "binding_key", "path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_grant_scope_entries_project_id_grant_id",
                schema: "sdm",
                table: "grant_scope_entries",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_handoff_checkpoints_project_id_grant_id",
                schema: "sdm",
                table: "handoff_checkpoints",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_handoff_checkpoints_project_id_task_id",
                schema: "sdm",
                table: "handoff_checkpoints",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_milestones_project_id_code",
                schema: "sdm",
                table: "milestones",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_policy_assignments_project_id_policy_id",
                schema: "sdm",
                table: "policy_assignments",
                columns: new[] { "project_id", "policy_id" });

            migrationBuilder.CreateIndex(
                name: "ix_policy_assignments_project_id_scope_key_sequence",
                schema: "sdm",
                table: "policy_assignments",
                columns: new[] { "project_id", "scope_key", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_policy_assignments_repository_id",
                schema: "sdm",
                table: "policy_assignments",
                column: "repository_id");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_decisions_decided_by",
                schema: "sdm",
                table: "proposal_decisions",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "ix_proposal_decisions_project_id_proposal_id",
                schema: "sdm",
                table: "proposal_decisions",
                columns: new[] { "project_id", "proposal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_decisions_proposal_id",
                schema: "sdm",
                table: "proposal_decisions",
                column: "proposal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_proposal_tasks_project_id_proposal_id",
                schema: "sdm",
                table: "proposal_tasks",
                columns: new[] { "project_id", "proposal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_tasks_project_id_task_id",
                schema: "sdm",
                table: "proposal_tasks",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_proposal_tasks_task_id",
                schema: "sdm",
                table: "proposal_tasks",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_requirement_revisions_project_id_requirement_id",
                schema: "sdm",
                table: "requirement_revisions",
                columns: new[] { "project_id", "requirement_id" });

            migrationBuilder.CreateIndex(
                name: "ix_requirement_revisions_requirement_id_revision",
                schema: "sdm",
                table: "requirement_revisions",
                columns: new[] { "requirement_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_requirements_project_id_code",
                schema: "sdm",
                table: "requirements",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_requirements_project_id_milestone_id",
                schema: "sdm",
                table: "requirements",
                columns: new[] { "project_id", "milestone_id" });

            migrationBuilder.CreateIndex(
                name: "ix_risk_records_owner_id",
                schema: "sdm",
                table: "risk_records",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_risk_records_project_id_code",
                schema: "sdm",
                table: "risk_records",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_risk_records_project_id_task_id",
                schema: "sdm",
                table: "risk_records",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_dependencies_prerequisite_id",
                schema: "sdm",
                table: "task_dependencies",
                column: "prerequisite_id");

            migrationBuilder.CreateIndex(
                name: "ix_task_dependencies_project_id_prerequisite_id",
                schema: "sdm",
                table: "task_dependencies",
                columns: new[] { "project_id", "prerequisite_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_dependencies_project_id_task_id",
                schema: "sdm",
                table: "task_dependencies",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_repositories_installation_id",
                schema: "sdm",
                table: "task_repositories",
                column: "installation_id");

            migrationBuilder.CreateIndex(
                name: "ix_task_repositories_project_id_task_id",
                schema: "sdm",
                table: "task_repositories",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_repositories_repository_id",
                schema: "sdm",
                table: "task_repositories",
                column: "repository_id");

            migrationBuilder.CreateIndex(
                name: "ix_task_repositories_task_id_repository_id_ref_name",
                schema: "sdm",
                table: "task_repositories",
                columns: new[] { "task_id", "repository_id", "ref_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_task_requirement_links_project_id_requirement_revision_id",
                schema: "sdm",
                table: "task_requirement_links",
                columns: new[] { "project_id", "requirement_revision_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_requirement_links_project_id_task_id",
                schema: "sdm",
                table: "task_requirement_links",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_requirement_links_requirement_revision_id",
                schema: "sdm",
                table: "task_requirement_links",
                column: "requirement_revision_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION sdm.governance_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER requirements_no_update_delete BEFORE UPDATE OR DELETE ON sdm.requirements
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER requirement_revisions_no_update_delete BEFORE UPDATE OR DELETE ON sdm.requirement_revisions
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER approval_proposals_no_update_delete BEFORE UPDATE OR DELETE ON sdm.approval_proposals
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER proposal_tasks_no_update_delete BEFORE UPDATE OR DELETE ON sdm.proposal_tasks
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER proposal_decisions_no_update_delete BEFORE UPDATE OR DELETE ON sdm.proposal_decisions
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER execution_grants_no_update_delete BEFORE UPDATE OR DELETE ON sdm.execution_grants
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_scope_entries_no_update_delete BEFORE UPDATE OR DELETE ON sdm.grant_scope_entries
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_operations_no_update_delete BEFORE UPDATE OR DELETE ON sdm.grant_operations
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_gates_no_update_delete BEFORE UPDATE OR DELETE ON sdm.grant_gates
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_revocations_no_update_delete BEFORE UPDATE OR DELETE ON sdm.grant_revocations
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_policies_no_update_delete BEFORE UPDATE OR DELETE ON sdm.governance_policies
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER policy_assignments_no_update_delete BEFORE UPDATE OR DELETE ON sdm.policy_assignments
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER architecture_decisions_no_update_delete BEFORE UPDATE OR DELETE ON sdm.architecture_decisions
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER handoff_checkpoints_no_update_delete BEFORE UPDATE OR DELETE ON sdm.handoff_checkpoints
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_idempotency_no_update BEFORE UPDATE ON sdm.governance_idempotency
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_controls_no_delete BEFORE DELETE ON sdm.governance_controls
                    FOR EACH ROW EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER milestones_no_truncate BEFORE TRUNCATE ON sdm.milestones
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER requirements_no_truncate BEFORE TRUNCATE ON sdm.requirements
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER requirement_revisions_no_truncate BEFORE TRUNCATE ON sdm.requirement_revisions
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER development_tasks_no_truncate BEFORE TRUNCATE ON sdm.development_tasks
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER task_dependencies_no_truncate BEFORE TRUNCATE ON sdm.task_dependencies
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER task_requirement_links_no_truncate BEFORE TRUNCATE ON sdm.task_requirement_links
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER task_repositories_no_truncate BEFORE TRUNCATE ON sdm.task_repositories
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER approval_proposals_no_truncate BEFORE TRUNCATE ON sdm.approval_proposals
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER proposal_tasks_no_truncate BEFORE TRUNCATE ON sdm.proposal_tasks
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER proposal_decisions_no_truncate BEFORE TRUNCATE ON sdm.proposal_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER execution_grants_no_truncate BEFORE TRUNCATE ON sdm.execution_grants
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_scope_entries_no_truncate BEFORE TRUNCATE ON sdm.grant_scope_entries
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_operations_no_truncate BEFORE TRUNCATE ON sdm.grant_operations
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_gates_no_truncate BEFORE TRUNCATE ON sdm.grant_gates
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER grant_revocations_no_truncate BEFORE TRUNCATE ON sdm.grant_revocations
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_controls_no_truncate BEFORE TRUNCATE ON sdm.governance_controls
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_idempotency_no_truncate BEFORE TRUNCATE ON sdm.governance_idempotency
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER governance_policies_no_truncate BEFORE TRUNCATE ON sdm.governance_policies
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER policy_assignments_no_truncate BEFORE TRUNCATE ON sdm.policy_assignments
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER architecture_decisions_no_truncate BEFORE TRUNCATE ON sdm.architecture_decisions
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER risk_records_no_truncate BEFORE TRUNCATE ON sdm.risk_records
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                CREATE TRIGGER handoff_checkpoints_no_truncate BEFORE TRUNCATE ON sdm.handoff_checkpoints
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.governance_append_only();
                INSERT INTO sdm.governance_controls (scope_key, project_id, is_stopped, epoch, version, reason, changed_by, changed_at)
                    VALUES ('global', NULL, false, 1, 1, 'initial', NULL, now());
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'sdm_app') THEN
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.requirements FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.requirement_revisions FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.approval_proposals FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.proposal_tasks FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.proposal_decisions FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.execution_grants FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.grant_scope_entries FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.grant_operations FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.grant_gates FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.grant_revocations FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.governance_policies FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.policy_assignments FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.architecture_decisions FROM sdm_app;
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.handoff_checkpoints FROM sdm_app;
                        REVOKE UPDATE, TRUNCATE ON sdm.governance_idempotency FROM sdm_app;
                        REVOKE DELETE, TRUNCATE ON sdm.governance_controls FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.milestones FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.development_tasks FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.task_dependencies FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.task_requirement_links FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.task_repositories FROM sdm_app;
                        REVOKE TRUNCATE ON sdm.risk_records FROM sdm_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS sdm.governance_append_only() CASCADE;");
            migrationBuilder.DropTable(
                name: "architecture_decisions",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "governance_controls",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "governance_idempotency",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "grant_gates",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "grant_operations",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "grant_revocations",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "grant_scope_entries",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "handoff_checkpoints",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "policy_assignments",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "proposal_tasks",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "risk_records",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "task_dependencies",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "task_repositories",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "task_requirement_links",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "execution_grants",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "governance_policies",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "development_tasks",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "requirement_revisions",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "proposal_decisions",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "requirements",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "approval_proposals",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "milestones",
                schema: "sdm");
        }
    }
}
