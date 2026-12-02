using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "integration_decisions",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    bundle_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_integration_decisions", x => x.id);
                    table.CheckConstraint("ck_integration_decisions_outcome", "outcome IN ('Integrate', 'Reject')");
                    table.CheckConstraint("ck_integration_decisions_reason", "outcome <> 'Reject' OR reason IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_integration_decisions_asp_net_users_decided_by",
                        column: x => x.decided_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_decisions_execution_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalSchema: "sdm",
                        principalTable: "execution_candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_integration_decisions_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_integration_decisions_candidate_id",
                schema: "sdm",
                table: "integration_decisions",
                column: "candidate_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_integration_decisions_decided_by",
                schema: "sdm",
                table: "integration_decisions",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "ix_integration_decisions_execution_id",
                schema: "sdm",
                table: "integration_decisions",
                column: "execution_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_decisions_project_id",
                schema: "sdm",
                table: "integration_decisions",
                column: "project_id");
        
            // Owner decisions are immutable evidence: the runtime role may only insert and read them.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON sdm.integration_decisions FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "integration_decisions",
                schema: "sdm");
        }
    }
}
