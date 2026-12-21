using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "contact_id",
                table: "customer_user_accounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_contacts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    phone = table.Column<string>(type: "text", nullable: false),
                    position = table.Column<string>(type: "text", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_contacts", x => x.id);
                    table.UniqueConstraint("AK_customer_contacts_customer_id_id", x => new { x.customer_id, x.id });
                    table.ForeignKey(
                        name: "FK_customer_contacts_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_user_accounts_customer_id_contact_id",
                table: "customer_user_accounts",
                columns: new[] { "customer_id", "contact_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_user_accounts_contact_id",
                table: "customer_user_accounts",
                column: "contact_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_customer_id",
                table: "customer_contacts",
                column: "customer_id");

            migrationBuilder.AddForeignKey(
                name: "FK_customer_user_accounts_customer_contacts_customer_id_contac~",
                table: "customer_user_accounts",
                columns: new[] { "customer_id", "contact_id" },
                principalTable: "customer_contacts",
                principalColumns: new[] { "customer_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_customer_user_accounts_customer_contacts_customer_id_contac~",
                table: "customer_user_accounts");

            migrationBuilder.DropTable(
                name: "customer_contacts");

            migrationBuilder.DropIndex(
                name: "IX_customer_user_accounts_customer_id_contact_id",
                table: "customer_user_accounts");

            migrationBuilder.DropIndex(
                name: "ux_customer_user_accounts_contact_id",
                table: "customer_user_accounts");

            migrationBuilder.DropColumn(
                name: "contact_id",
                table: "customer_user_accounts");
        }
    }
}
