using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreparedPatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "prepared_patches",
                schema: "sdm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patch = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prepared_patches", x => x.id);
                    table.CheckConstraint("ck_prepared_patches_sha", "sha256 ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_prepared_patches_asp_net_users_uploaded_by",
                        column: x => x.uploaded_by,
                        principalSchema: "sdm",
                        principalTable: "identity_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_prepared_patches_development_tasks_task_id",
                        column: x => x.task_id,
                        principalSchema: "sdm",
                        principalTable: "development_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_prepared_patches_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "sdm",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_prepared_patches_project_id",
                schema: "sdm",
                table: "prepared_patches",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_prepared_patches_task_id_uploaded_at",
                schema: "sdm",
                table: "prepared_patches",
                columns: new[] { "task_id", "uploaded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prepared_patches_uploaded_by",
                schema: "sdm",
                table: "prepared_patches",
                column: "uploaded_by");
        
            // Uploaded patches are evidence: the runtime role may only insert and read them.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON sdm.prepared_patches FROM sdm_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prepared_patches",
                schema: "sdm");
        }
    }
}
