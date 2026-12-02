using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Deliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_ref = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    base_ref = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    commit_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    commit_sha = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    pull_request_number = table.Column<long>(type: "bigint", nullable: true),
                    pull_request_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deliveries", x => x.id);
                    table.CheckConstraint("ck_deliveries_delivered", "state <> 'Delivered' OR pull_request_number IS NOT NULL");
                    table.CheckConstraint("ck_deliveries_pushed", "state NOT IN ('Pushed', 'Delivered') OR commit_sha IS NOT NULL");
                    table.CheckConstraint("ck_deliveries_state", "state IN ('Pending', 'Pushed', 'Delivered', 'Failed')");
                    table.CheckConstraint("ck_deliveries_target", "target_ref NOT IN ('main', 'master') AND target_ref NOT LIKE 'release/%'");
                    table.ForeignKey(
                        name: "fk_deliveries_execution_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalSchema: "sdm",
                        principalTable: "execution_candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deliveries_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_candidate_id",
                schema: "sdm",
                table: "deliveries",
                column: "candidate_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_execution_id",
                schema: "sdm",
                table: "deliveries",
                column: "execution_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_project_id",
                schema: "sdm",
                table: "deliveries",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_state_next_attempt_at",
                schema: "sdm",
                table: "deliveries",
                columns: new[] { "state", "next_attempt_at" });
        
            // Delivery rows change state but are never deleted.
            migrationBuilder.Sql("REVOKE DELETE, TRUNCATE ON sdm.deliveries FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "sdm");
        }
    }
}
