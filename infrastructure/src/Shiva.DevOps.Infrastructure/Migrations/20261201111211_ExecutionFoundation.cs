using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExecutionFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "execution_requests",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    binding_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    target_ref = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    evaluation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    evaluation_reasons = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    global_epoch = table.Column<long>(type: "bigint", nullable: false),
                    project_epoch = table.Column<long>(type: "bigint", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finish_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_execution_requests", x => x.id);
                    table.CheckConstraint("ck_execution_requests_finished", "(state IN ('Admitted', 'Running')) = (finished_at IS NULL)");
                    table.CheckConstraint("ck_execution_requests_operation", "operation IN ('LocalImplement', 'LocalVerify')");
                    table.CheckConstraint("ck_execution_requests_state", "state IN ('Admitted', 'Running', 'CandidateReady', 'Failed', 'Cancelled')");
                    table.CheckConstraint("ck_execution_requests_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_execution_requests_asp_net_users_requested_by",
                        column: x => x.requested_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_requests_development_tasks_project_id_task_id",
                        columns: x => new { x.project_id, x.task_id },
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_requests_execution_grants_project_id_grant_id",
                        columns: x => new { x.project_id, x.grant_id },
                        principalSchema: "sdm",
                        principalTable: "execution_grants",
                        principalColumns: new[] { "project_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_requests_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_execution_requests_project_id_grant_id",
                schema: "sdm",
                table: "execution_requests",
                columns: new[] { "project_id", "grant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_requests_project_id_state",
                schema: "sdm",
                table: "execution_requests",
                columns: new[] { "project_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_requests_project_id_task_id",
                schema: "sdm",
                table: "execution_requests",
                columns: new[] { "project_id", "task_id" });

            migrationBuilder.CreateIndex(
                name: "ix_execution_requests_requested_by",
                schema: "sdm",
                table: "execution_requests",
                column: "requested_by");

            migrationBuilder.CreateIndex(
                name: "ux_execution_requests_one_active_per_task",
                schema: "sdm",
                table: "execution_requests",
                column: "task_id",
                unique: true,
                filter: "state IN ('Admitted', 'Running')");

            // Runtime role: executions are never deleted (history is kept); state changes are audited.
            migrationBuilder.Sql("REVOKE DELETE, TRUNCATE ON sdm.execution_requests FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "execution_requests",
                schema: "sdm");
        }
    }
}
