using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S53RepairTaskPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "repair_tasks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    planned_hours = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    actual_hours = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    client_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    request_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repair_tasks", x => x.id);
                    table.CheckConstraint("ck_repair_tasks_actual_hours", "actual_hours IS NULL OR actual_hours >= 0");
                    table.CheckConstraint("ck_repair_tasks_client_key", "(client_key IS NULL AND request_fingerprint IS NULL) OR (client_key IS NOT NULL AND request_fingerprint IS NOT NULL AND char_length(client_key) BETWEEN 1 AND 128 AND char_length(request_fingerprint) = 64)");
                    table.CheckConstraint("ck_repair_tasks_description_not_empty", "btrim(description, E'\\u0009\\u000A\\u000B\\u000C\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000\\u2001\\u2002\\u2003\\u2004\\u2005\\u2006\\u2007\\u2008\\u2009\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000') <> ''");
                    table.CheckConstraint("ck_repair_tasks_planned_hours", "planned_hours >= 0");
                    table.CheckConstraint("ck_repair_tasks_status", "status IN ('PLANNED','IN_PROGRESS','COMPLETED','CANCELLED')");
                    table.ForeignKey(
                        name: "FK_repair_tasks_work_orders_work_order_id",
                        column: x => x.work_order_id,
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_repair_tasks_work_order_id",
                table: "repair_tasks",
                column: "work_order_id");

            migrationBuilder.CreateIndex(
                name: "ux_repair_tasks_work_order_client_key",
                table: "repair_tasks",
                columns: new[] { "work_order_id", "client_key" },
                unique: true,
                filter: "client_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "repair_tasks");
        }
    }
}
