using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActiveReservationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_part_reservations_work_order_id",
                table: "part_reservations");

            migrationBuilder.CreateIndex(
                name: "ux_part_reservations_active",
                table: "part_reservations",
                columns: new[] { "work_order_id", "part_id" },
                unique: true,
                filter: "status IN ('Pending', 'Reserved', 'PendingRelease')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_part_reservations_active",
                table: "part_reservations");

            migrationBuilder.CreateIndex(
                name: "IX_part_reservations_work_order_id",
                table: "part_reservations",
                column: "work_order_id");
        }
    }
}
