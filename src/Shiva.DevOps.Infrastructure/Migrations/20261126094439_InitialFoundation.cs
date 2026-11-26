using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sdm");

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: true),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_events", x => x.id);
                    table.CheckConstraint("ck_audit_events_outcome", "outcome IN ('Succeeded', 'Denied', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "github_accounts",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<long>(type: "bigint", nullable: false),
                    login = table.Column<string>(type: "character varying(39)", maxLength: 39, nullable: false),
                    account_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_github_accounts", x => x.id);
                    table.CheckConstraint("ck_github_accounts_external_id", "external_id > 0");
                    table.CheckConstraint("ck_github_accounts_provider", "provider IN ('GitHub')");
                    table.CheckConstraint("ck_github_accounts_type", "account_type IN ('User', 'Organization')");
                });

            migrationBuilder.CreateTable(
                name: "identity_roles",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "identity_users",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    security_stamp = table.Column<string>(type: "text", nullable: true),
                    concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                    phone_number = table.Column<string>(type: "text", nullable: true),
                    phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    access_failed_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    retry_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                    table.CheckConstraint("ck_outbox_messages_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_outbox_messages_payload", "jsonb_typeof(payload) = 'object'");
                    table.CheckConstraint("ck_outbox_messages_state", "state IN ('Pending', 'Dispatched', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                    table.CheckConstraint("ck_projects_code", "code ~ '^[A-Z][A-Z0-9-]{1,31}$'");
                    table.CheckConstraint("ck_projects_status", "status IN ('Active', 'Paused', 'Archived')");
                    table.CheckConstraint("ck_projects_version", "version >= 1");
                });

            migrationBuilder.CreateTable(
                name: "system_settings",
                schema: "sdm",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_system_settings", x => x.key);
                    table.CheckConstraint("ck_system_settings_key", "key ~ '^[a-z][a-z0-9.-]{1,99}$' AND version >= 1");
                });

            migrationBuilder.CreateTable(
                name: "github_installations",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    app_registration_ref = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    installation_id = table.Column<long>(type: "bigint", nullable: false),
                    provider_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_github_installations", x => x.id);
                    table.CheckConstraint("ck_github_installations_installation_id", "installation_id > 0");
                    table.CheckConstraint("ck_github_installations_mode", "provider_mode IN ('Synthetic', 'GitHub')");
                    table.CheckConstraint("ck_github_installations_status", "status IN ('Active', 'Restricted', 'Suspended')");
                    table.ForeignKey(
                        name: "fk_github_installations_github_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "sdm",
                        principalTable: "github_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "repositories",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    visibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    default_branch = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    provider_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_repositories", x => x.id);
                    table.CheckConstraint("ck_repositories_external_id", "external_id > 0");
                    table.CheckConstraint("ck_repositories_mode", "provider_mode IN ('Synthetic', 'GitHub')");
                    table.CheckConstraint("ck_repositories_provider", "provider IN ('GitHub')");
                    table.CheckConstraint("ck_repositories_version", "version >= 1");
                    table.CheckConstraint("ck_repositories_visibility", "visibility IN ('Public', 'Private', 'Internal')");
                    table.ForeignKey(
                        name: "fk_repositories_github_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "sdm",
                        principalTable: "github_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "identity_role_claims",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_role_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_identity_role_claims_asp_net_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "sdm",
                        principalTable: "identity_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "identity_user_claims",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "text", nullable: true),
                    claim_value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_user_claims", x => x.id);
                    table.ForeignKey(
                        name: "fk_identity_user_claims_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "identity_user_logins",
                schema: "sdm",
                columns: table => new
                {
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    provider_key = table.Column<string>(type: "text", nullable: false),
                    provider_display_name = table.Column<string>(type: "text", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_user_logins", x => new { x.login_provider, x.provider_key });
                    table.ForeignKey(
                        name: "fk_identity_user_logins_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "identity_user_roles",
                schema: "sdm",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_user_roles", x => new { x.user_id, x.role_id });
                    table.ForeignKey(
                        name: "fk_identity_user_roles_asp_net_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "sdm",
                        principalTable: "identity_roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_identity_user_roles_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "identity_user_tokens",
                schema: "sdm",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    login_provider = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_identity_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                    table.ForeignKey(
                        name: "fk_identity_user_tokens_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_memberships",
                schema: "sdm",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_memberships", x => new { x.project_id, x.user_id });
                    table.CheckConstraint("ck_project_memberships_role", "role IN ('Observer', 'Auditor')");
                    table.ForeignKey(
                        name: "fk_project_memberships_asp_net_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_memberships_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sync_jobs",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fencing_version = table.Column<long>(type: "bigint", nullable: false),
                    last_error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_jobs", x => x.id);
                    table.CheckConstraint("ck_sync_jobs_counters", "attempts >= 0 AND fencing_version >= 0");
                    table.CheckConstraint("ck_sync_jobs_lease", "(lease_owner IS NULL) = (lease_until IS NULL)");
                    table.CheckConstraint("ck_sync_jobs_state", "state IN ('Queued', 'Running', 'Retrying', 'Succeeded', 'Partial', 'Blocked', 'Failed')");
                    table.ForeignKey(
                        name: "fk_sync_jobs_github_installations_installation_id",
                        column: x => x.installation_id,
                        principalSchema: "sdm",
                        principalTable: "github_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installation_repositories",
                schema: "sdm",
                columns: table => new
                {
                    installation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_installation_repositories", x => new { x.installation_id, x.repository_id });
                    table.CheckConstraint("ck_installation_repositories_access", "access_state IN ('Discovered', 'Registered', 'Accessible', 'Stale', 'AccessLost', 'Suspended', 'Archived', 'Unknown')");
                    table.ForeignKey(
                        name: "fk_installation_repositories_github_installations_installation~",
                        column: x => x.installation_id,
                        principalSchema: "sdm",
                        principalTable: "github_installations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_installation_repositories_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pipeline_observations",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_run_id = table.Column<long>(type: "bigint", nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    head_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    conclusion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pipeline_observations", x => x.id);
                    table.CheckConstraint("ck_pipeline_observations_conclusion", "conclusion IN ('None', 'Success', 'Failure', 'Cancelled', 'Skipped', 'TimedOut', 'ActionRequired', 'Neutral')");
                    table.CheckConstraint("ck_pipeline_observations_head", "head_sha ~ '^([0-9a-f]{40}|[0-9a-f]{64})$'");
                    table.CheckConstraint("ck_pipeline_observations_run", "external_run_id > 0 AND attempt >= 1");
                    table.CheckConstraint("ck_pipeline_observations_status", "status IN ('Queued', 'InProgress', 'Completed')");
                    table.ForeignKey(
                        name: "fk_pipeline_observations_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_repositories",
                schema: "sdm",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    associated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_repositories", x => new { x.project_id, x.repository_id });
                    table.ForeignKey(
                        name: "fk_project_repositories_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_repositories_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pull_request_observations",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    head_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    base_ref = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pull_request_observations", x => x.id);
                    table.CheckConstraint("ck_pull_request_observations_head", "head_sha ~ '^([0-9a-f]{40}|[0-9a-f]{64})$'");
                    table.CheckConstraint("ck_pull_request_observations_number", "number > 0");
                    table.CheckConstraint("ck_pull_request_observations_state", "state IN ('Open', 'Closed', 'Merged')");
                    table.ForeignKey(
                        name: "fk_pull_request_observations_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "repository_refs",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ref_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    commit_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tree_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_repository_refs", x => x.id);
                    table.CheckConstraint("ck_repository_refs_commit", "commit_sha ~ '^([0-9a-f]{40}|[0-9a-f]{64})$'");
                    table.CheckConstraint("ck_repository_refs_tree", "tree_sha IS NULL OR tree_sha ~ '^([0-9a-f]{40}|[0-9a-f]{64})$'");
                    table.ForeignKey(
                        name: "fk_repository_refs_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sync_runs",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fencing_version = table.Column<long>(type: "bigint", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    disposition = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    complete_inventory = table.Column<bool>(type: "boolean", nullable: false),
                    error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_runs", x => x.id);
                    table.CheckConstraint("ck_sync_runs_disposition", "disposition IS NULL OR disposition IN ('Complete', 'Partial', 'RateLimited', 'PermissionDenied', 'ProviderUnavailable', 'InvalidResponse', 'StaleLease')");
                    table.ForeignKey(
                        name: "fk_sync_runs_sync_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "sdm",
                        principalTable: "sync_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sync_inventory_entries",
                schema: "sdm",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_access_state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sync_inventory_entries", x => new { x.run_id, x.repository_id });
                    table.CheckConstraint("ck_sync_inventory_entries_access", "observed_access_state IN ('Discovered', 'Registered', 'Accessible', 'Stale', 'AccessLost', 'Suspended', 'Archived', 'Unknown')");
                    table.ForeignKey(
                        name: "fk_sync_inventory_entries_repositories_repository_id",
                        column: x => x.repository_id,
                        principalSchema: "sdm",
                        principalTable: "repositories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sync_inventory_entries_sync_runs_run_id",
                        column: x => x.run_id,
                        principalSchema: "sdm",
                        principalTable: "sync_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_created_at",
                schema: "sdm",
                table: "audit_events",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_project_id",
                schema: "sdm",
                table: "audit_events",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_github_accounts_provider_external_id",
                schema: "sdm",
                table: "github_accounts",
                columns: new[] { "provider", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_github_installations_account_id",
                schema: "sdm",
                table: "github_installations",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_github_installations_app_registration_ref_installation_id",
                schema: "sdm",
                table: "github_installations",
                columns: new[] { "app_registration_ref", "installation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_identity_role_claims_role_id",
                schema: "sdm",
                table: "identity_role_claims",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "role_name_index",
                schema: "sdm",
                table: "identity_roles",
                column: "normalized_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_identity_user_claims_user_id",
                schema: "sdm",
                table: "identity_user_claims",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_identity_user_logins_user_id",
                schema: "sdm",
                table: "identity_user_logins",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_identity_user_roles_role_id",
                schema: "sdm",
                table: "identity_user_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "email_index",
                schema: "sdm",
                table: "identity_users",
                column: "normalized_email");

            migrationBuilder.CreateIndex(
                name: "user_name_index",
                schema: "sdm",
                table: "identity_users",
                column: "normalized_user_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_installation_repositories_repository_id",
                schema: "sdm",
                table: "installation_repositories",
                column: "repository_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_state_retry_at",
                schema: "sdm",
                table: "outbox_messages",
                columns: new[] { "state", "retry_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pipeline_observations_repository_id_external_run_id_attempt",
                schema: "sdm",
                table: "pipeline_observations",
                columns: new[] { "repository_id", "external_run_id", "attempt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_project_memberships_user_id",
                schema: "sdm",
                table: "project_memberships",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_project_repositories_repository_id",
                schema: "sdm",
                table: "project_repositories",
                column: "repository_id");

            migrationBuilder.CreateIndex(
                name: "ix_projects_code",
                schema: "sdm",
                table: "projects",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pull_request_observations_repository_id_number",
                schema: "sdm",
                table: "pull_request_observations",
                columns: new[] { "repository_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_repositories_account_id",
                schema: "sdm",
                table: "repositories",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_repositories_provider_external_id",
                schema: "sdm",
                table: "repositories",
                columns: new[] { "provider", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_repository_refs_repository_id_ref_name",
                schema: "sdm",
                table: "repository_refs",
                columns: new[] { "repository_id", "ref_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sync_inventory_entries_repository_id",
                schema: "sdm",
                table: "sync_inventory_entries",
                column: "repository_id");

            migrationBuilder.CreateIndex(
                name: "ix_sync_jobs_installation_id_idempotency_key",
                schema: "sdm",
                table: "sync_jobs",
                columns: new[] { "installation_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sync_jobs_state_next_attempt_at",
                schema: "sdm",
                table: "sync_jobs",
                columns: new[] { "state", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ux_sync_jobs_one_running",
                schema: "sdm",
                table: "sync_jobs",
                column: "installation_id",
                unique: true,
                filter: "state = 'Running'");

            migrationBuilder.CreateIndex(
                name: "ix_sync_runs_job_id_started_at",
                schema: "sdm",
                table: "sync_runs",
                columns: new[] { "job_id", "started_at" });

            // Audit history is append-only for every role: block UPDATE, DELETE and TRUNCATE at the database level.
            migrationBuilder.Sql("""
                CREATE FUNCTION sdm.audit_events_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_events is append-only' USING ERRCODE = 'insufficient_privilege';
                END;
                $$;
                CREATE TRIGGER audit_events_no_update_delete BEFORE UPDATE OR DELETE ON sdm.audit_events
                    FOR EACH ROW EXECUTE FUNCTION sdm.audit_events_append_only();
                CREATE TRIGGER audit_events_no_truncate BEFORE TRUNCATE ON sdm.audit_events
                    FOR EACH STATEMENT EXECUTE FUNCTION sdm.audit_events_append_only();
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'sdm_app') THEN
                        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.audit_events FROM sdm_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS audit_events_no_truncate ON sdm.audit_events; DROP TRIGGER IF EXISTS audit_events_no_update_delete ON sdm.audit_events; DROP FUNCTION IF EXISTS sdm.audit_events_append_only();");

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_role_claims",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_user_claims",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_user_logins",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_user_roles",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_user_tokens",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "installation_repositories",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "pipeline_observations",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "project_memberships",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "project_repositories",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "pull_request_observations",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "repository_refs",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "sync_inventory_entries",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "system_settings",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_roles",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "identity_users",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "repositories",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "sync_runs",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "sync_jobs",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "github_installations",
                schema: "sdm");

            migrationBuilder.DropTable(
                name: "github_accounts",
                schema: "sdm");
        }
    }
}
