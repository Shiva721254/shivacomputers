using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExecutionCandidates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "execution_candidates",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fence = table.Column<long>(type: "bigint", nullable: false),
                    baseline_commit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    baseline_tree = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    patch = table.Column<string>(type: "text", nullable: false),
                    patch_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    document = table.Column<string>(type: "text", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_execution_candidates", x => x.id);
                    table.CheckConstraint("ck_execution_candidates_digest", "digest ~ '^[0-9a-f]{64}$' AND patch_sha256 ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_execution_candidates_fence", "fence >= 1");
                    table.ForeignKey(
                        name: "fk_execution_candidates_execution_requests_execution_id",
                        column: x => x.execution_id,
                        principalSchema: "sdm",
                        principalTable: "execution_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_execution_candidates_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_execution_candidates_digest",
                schema: "sdm",
                table: "execution_candidates",
                column: "digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_execution_candidates_execution_id",
                schema: "sdm",
                table: "execution_candidates",
                column: "execution_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_execution_candidates_project_id",
                schema: "sdm",
                table: "execution_candidates",
                column: "project_id");

            // Candidates are immutable evidence: the runtime role may only insert and read them.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON sdm.execution_candidates FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "execution_candidates",
                schema: "sdm");
        }
    }
}
