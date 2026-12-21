using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S71ReworkReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "rework_reason",
                table: "work_orders",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("UPDATE work_orders SET rework_reason = 'legacy_rework' WHERE status = 'Rework' AND btrim(rework_reason) = ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_work_orders_rework_reason",
                table: "work_orders",
                sql: "status <> 'Rework' OR btrim(rework_reason) <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_work_orders_rework_reason",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "rework_reason",
                table: "work_orders");
        }
    }
}
