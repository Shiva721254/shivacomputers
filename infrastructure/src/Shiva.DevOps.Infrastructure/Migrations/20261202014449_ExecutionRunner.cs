using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExecutionRunner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "fencing_version",
                schema: "sdm",
                table: "execution_requests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "lease_expires_at",
                schema: "sdm",
                table: "execution_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lease_owner",
                schema: "sdm",
                table: "execution_requests",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "started_at",
                schema: "sdm",
                table: "execution_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_execution_requests_lease",
                schema: "sdm",
                table: "execution_requests",
                sql: "(state = 'Running') = (lease_owner IS NOT NULL AND lease_expires_at IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_execution_requests_lease",
                schema: "sdm",
                table: "execution_requests");

            migrationBuilder.DropColumn(
                name: "fencing_version",
                schema: "sdm",
                table: "execution_requests");

            migrationBuilder.DropColumn(
                name: "lease_expires_at",
                schema: "sdm",
                table: "execution_requests");

            migrationBuilder.DropColumn(
                name: "lease_owner",
                schema: "sdm",
                table: "execution_requests");

            migrationBuilder.DropColumn(
                name: "started_at",
                schema: "sdm",
                table: "execution_requests");
        }
    }
}
