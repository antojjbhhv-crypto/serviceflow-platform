using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S86RetentionPii : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonymized_at",
                table: "customers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "anonymized_by",
                table: "customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_customers_anonymized_by",
                table: "customers",
                column: "anonymized_by");

            migrationBuilder.AddForeignKey(
                name: "FK_customers_users_anonymized_by",
                table: "customers",
                column: "anonymized_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION purge_expired_audit_logs()
                RETURNS integer
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = public
                AS $$
                DECLARE
                    deleted_count integer;
                BEGIN
                    EXECUTE 'ALTER TABLE audit_logs DISABLE TRIGGER trg_audit_logs_append_only';
                    DELETE FROM audit_logs
                    WHERE created_at < clock_timestamp() - interval '24 months';
                    GET DIAGNOSTICS deleted_count = ROW_COUNT;
                    EXECUTE 'ALTER TABLE audit_logs ENABLE TRIGGER trg_audit_logs_append_only';
                    RETURN deleted_count;
                EXCEPTION
                    WHEN OTHERS THEN
                        EXECUTE 'ALTER TABLE audit_logs ENABLE TRIGGER trg_audit_logs_append_only';
                        RAISE;
                END;
                $$;
                REVOKE ALL ON FUNCTION purge_expired_audit_logs() FROM PUBLIC;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS purge_expired_audit_logs();");

            migrationBuilder.DropForeignKey(
                name: "FK_customers_users_anonymized_by",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "IX_customers_anonymized_by",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "anonymized_at",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "anonymized_by",
                table: "customers");
        }
    }
}
