using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CandidateReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidate_reviews",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    verdict = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_reviews", x => x.id);
                    table.CheckConstraint("ck_candidate_reviews_notes", "verdict <> 'ChangesRequested' OR notes IS NOT NULL");
                    table.CheckConstraint("ck_candidate_reviews_verdict", "verdict IN ('Accept', 'ChangesRequested')");
                    table.ForeignKey(
                        name: "fk_candidate_reviews_asp_net_users_reviewer_id",
                        column: x => x.reviewer_id,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_reviews_execution_candidates_candidate_id",
                        column: x => x.candidate_id,
                        principalSchema: "sdm",
                        principalTable: "execution_candidates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_candidate_reviews_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_candidate_reviews_candidate_id_reviewer_id",
                schema: "sdm",
                table: "candidate_reviews",
                columns: new[] { "candidate_id", "reviewer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_candidate_reviews_execution_id",
                schema: "sdm",
                table: "candidate_reviews",
                column: "execution_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_reviews_project_id",
                schema: "sdm",
                table: "candidate_reviews",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_candidate_reviews_reviewer_id",
                schema: "sdm",
                table: "candidate_reviews",
                column: "reviewer_id");
        
            // Reviews are immutable evidence: the runtime role may only insert and read them.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON sdm.candidate_reviews FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "candidate_reviews",
                schema: "sdm");
        }
    }
}
