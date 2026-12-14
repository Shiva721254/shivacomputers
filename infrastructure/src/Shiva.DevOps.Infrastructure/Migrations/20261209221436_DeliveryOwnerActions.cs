using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shiva.DevOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryOwnerActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_deliveries_state",
                schema: "sdm",
                table: "deliveries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_deliveries_state",
                schema: "sdm",
                table: "deliveries",
                sql: "state IN ('Pending', 'Pushed', 'Delivered', 'Failed', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_deliveries_state",
                schema: "sdm",
                table: "deliveries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_deliveries_state",
                schema: "sdm",
                table: "deliveries",
                sql: "state IN ('Pending', 'Pushed', 'Delivered', 'Failed')");
        }
    }
}
