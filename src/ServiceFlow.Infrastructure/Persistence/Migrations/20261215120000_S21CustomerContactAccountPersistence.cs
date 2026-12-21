using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S21CustomerContactAccountPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "customers",
                type: "text",
                nullable: false,
                defaultValue: "company");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                table: "customers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                table: "customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "archive_reason",
                table: "customers",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM customers
                        WHERE status NOT IN ('ACTIVE', 'INACTIVE', 'Active', 'Inactive')
                    ) THEN
                        RAISE EXCEPTION 'customers.status contains values outside the normalizable set'
                            USING ERRCODE = '23514';
                    END IF;
                END;
                $$;
                """);

            migrationBuilder.Sql("UPDATE customers SET status = 'ACTIVE' WHERE status = 'Active';");
            migrationBuilder.Sql("UPDATE customers SET status = 'INACTIVE' WHERE status = 'Inactive';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customers_kind",
                table: "customers",
                sql: "kind IN ('person','company')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customers_status",
                table: "customers",
                sql: "status IN ('ACTIVE','INACTIVE')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customers_name_not_empty",
                table: "customers",
                sql: "name ~ '[^[:space:]]'");

            migrationBuilder.AddForeignKey(
                name: "FK_customers_branches_branch_id",
                table: "customers",
                column: "branch_id",
                principalTable: "branches",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_customers_users_archived_by",
                table: "customers",
                column: "archived_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateIndex(
                name: "IX_customers_archived_by",
                table: "customers",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "IX_customers_branch_id",
                table: "customers",
                column: "branch_id");

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "customer_contacts",
                type: "text",
                nullable: false,
                defaultValue: "ACTIVE");

            migrationBuilder.CreateIndex(
                name: "ux_customer_contacts_primary",
                table: "customer_contacts",
                column: "customer_id",
                unique: true,
                filter: "is_primary = true");

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "customer_user_accounts",
                type: "text",
                nullable: false,
                defaultValue: "ACTIVE");

            migrationBuilder.DropPrimaryKey(
                name: "PK_customer_user_accounts",
                table: "customer_user_accounts");

            migrationBuilder.AddPrimaryKey(
                name: "PK_customer_user_accounts",
                table: "customer_user_accounts",
                column: "user_id");

            migrationBuilder.DropIndex(
                name: "IX_customer_user_accounts_user_id",
                table: "customer_user_accounts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_customer_user_accounts",
                table: "customer_user_accounts");

            migrationBuilder.AddPrimaryKey(
                name: "PK_customer_user_accounts",
                table: "customer_user_accounts",
                columns: new[] { "customer_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_user_accounts_user_id",
                table: "customer_user_accounts",
                column: "user_id");

            migrationBuilder.DropColumn(
                name: "status",
                table: "customer_user_accounts");

            migrationBuilder.DropIndex(
                name: "ux_customer_contacts_primary",
                table: "customer_contacts");

            migrationBuilder.DropColumn(
                name: "status",
                table: "customer_contacts");

            migrationBuilder.DropForeignKey(
                name: "FK_customers_users_archived_by",
                table: "customers");

            migrationBuilder.DropForeignKey(
                name: "FK_customers_branches_branch_id",
                table: "customers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customers_kind",
                table: "customers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customers_name_not_empty",
                table: "customers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customers_status",
                table: "customers");

            migrationBuilder.Sql("UPDATE customers SET status = 'Active' WHERE status = 'ACTIVE';");
            migrationBuilder.Sql("UPDATE customers SET status = 'Inactive' WHERE status = 'INACTIVE';");

            migrationBuilder.DropIndex(
                name: "IX_customers_archived_by",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "IX_customers_branch_id",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "archived_by",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "archive_reason",
                table: "customers");
        }
    }
}
