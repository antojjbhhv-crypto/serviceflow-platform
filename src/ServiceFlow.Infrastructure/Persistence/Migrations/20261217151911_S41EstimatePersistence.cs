using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S41EstimatePersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "estimates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    labor_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    parts_total = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    extra_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "char(3)", fixedLength: true, maxLength: 3, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "text", nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estimates", x => x.id);
                    table.CheckConstraint("ck_estimates_approval_metadata", "(status = 'Approved' AND approved_by IS NOT NULL AND approved_at IS NOT NULL AND rejection_reason = '') OR (status <> 'Approved' AND approved_by IS NULL AND approved_at IS NULL)");
                    table.CheckConstraint("ck_estimates_currency_format", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_estimates_rejection_metadata", "(status = 'Rejected' AND btrim(rejection_reason) <> '') OR (status <> 'Rejected' AND rejection_reason = '')");
                    table.CheckConstraint("ck_estimates_status", "status IN ('Draft','PendingApproval','Approved','Rejected')");
                    table.CheckConstraint("ck_estimates_totals_non_negative", "labor_total >= 0 AND parts_total >= 0 AND extra_total >= 0 AND total >= 0 AND total = labor_total + parts_total + extra_total");
                    table.CheckConstraint("ck_estimates_version_positive", "version >= 1");
                    table.ForeignKey(
                        name: "FK_estimates_users_approved_by",
                        column: x => x.approved_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_estimates_work_orders_work_order_id",
                        column: x => x.work_order_id,
                        principalTable: "work_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "estimate_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    estimate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estimate_items", x => x.id);
                    table.CheckConstraint("ck_estimate_items_kind", "kind IN ('Labor','Part','Extra')");
                    table.CheckConstraint("ck_estimate_items_part_reference", "(kind = 'Part' AND part_id IS NOT NULL) OR (kind <> 'Part' AND part_id IS NULL)");
                    table.CheckConstraint("ck_estimate_items_quantity_positive", "quantity > 0");
                    table.CheckConstraint("ck_estimate_items_unit_price_non_negative", "unit_price >= 0 AND line_total >= 0");
                    table.ForeignKey(
                        name: "FK_estimate_items_estimates_estimate_id",
                        column: x => x.estimate_id,
                        principalTable: "estimates",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "FK_estimate_items_parts_part_id",
                        column: x => x.part_id,
                        principalTable: "parts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_estimate_items_estimate_id",
                table: "estimate_items",
                column: "estimate_id");

            migrationBuilder.CreateIndex(
                name: "ix_estimate_items_part_id",
                table: "estimate_items",
                column: "part_id");

            migrationBuilder.CreateIndex(
                name: "IX_estimates_approved_by",
                table: "estimates",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ux_estimates_approved_per_work_order",
                table: "estimates",
                column: "work_order_id",
                unique: true,
                filter: "status = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "ux_estimates_work_order_version",
                table: "estimates",
                columns: new[] { "work_order_id", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "estimate_items");

            migrationBuilder.DropTable(
                name: "estimates");
        }
    }
}
