using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

/// <summary>Persists the M2/G2 cancellation initiator, reason and accountable actor.</summary>
public partial class S71WorkOrderCancellationMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Never invent an initiator or actor for historical cancellations. Require an explicit
        // operator backfill before applying this migration to a database that already contains them.
        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM work_orders WHERE status = 'Cancelled') THEN
                    RAISE EXCEPTION 'S7 cancellation migration blocked: work_orders contains historical Cancelled rows. Backfill cancel_initiator, cancel_reason_code, cancelled_by and cancelled_at from verified audit evidence first.';
                END IF;
            END $$;
            """);

        migrationBuilder.RenameColumn(
            name: "cancellation_reason",
            table: "work_orders",
            newName: "cancel_reason");

        migrationBuilder.AlterColumn<string>(
            name: "cancel_reason",
            table: "work_orders",
            type: "text",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "text");

        migrationBuilder.Sql("UPDATE work_orders SET cancel_reason = NULL WHERE status <> 'Cancelled';");

        migrationBuilder.AddColumn<string>(
            name: "cancel_initiator",
            table: "work_orders",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "cancel_reason_code",
            table: "work_orders",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "cancelled_by",
            table: "work_orders",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "cancelled_at",
            table: "work_orders",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_work_orders_cancelled_by",
            table: "work_orders",
            column: "cancelled_by");

        migrationBuilder.AddForeignKey(
            name: "FK_work_orders_users_cancelled_by",
            table: "work_orders",
            column: "cancelled_by",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddCheckConstraint(
            name: "ck_work_orders_cancellation_metadata",
            table: "work_orders",
            sql: "((status = 'Cancelled' AND cancel_initiator IN ('SERVICE_CENTER','CUSTOMER','SYSTEM') AND cancel_reason_code IN ('DUPLICATE','NOT_REPAIRABLE','CUSTOMER_DECLINED','PARTS_UNAVAILABLE','OTHER') AND cancel_reason IS NOT NULL AND btrim(cancel_reason) <> '' AND cancelled_by IS NOT NULL AND cancelled_at IS NOT NULL) OR (status <> 'Cancelled' AND cancel_initiator IS NULL AND cancel_reason_code IS NULL AND cancel_reason IS NULL AND cancelled_by IS NULL AND cancelled_at IS NULL))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_work_orders_cancellation_metadata",
            table: "work_orders");

        migrationBuilder.DropForeignKey(
            name: "FK_work_orders_users_cancelled_by",
            table: "work_orders");

        migrationBuilder.DropIndex(
            name: "IX_work_orders_cancelled_by",
            table: "work_orders");

        migrationBuilder.DropColumn(name: "cancel_initiator", table: "work_orders");
        migrationBuilder.DropColumn(name: "cancel_reason_code", table: "work_orders");
        migrationBuilder.DropColumn(name: "cancelled_by", table: "work_orders");
        migrationBuilder.DropColumn(name: "cancelled_at", table: "work_orders");

        migrationBuilder.RenameColumn(
            name: "cancel_reason",
            table: "work_orders",
            newName: "cancellation_reason");

        migrationBuilder.Sql("UPDATE work_orders SET cancellation_reason = '' WHERE cancellation_reason IS NULL;");

        migrationBuilder.AlterColumn<string>(
            name: "cancellation_reason",
            table: "work_orders",
            type: "text",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "text",
            oldNullable: true);
    }
}
