using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S32ServiceRequestContactReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "closed_reason",
                table: "service_requests",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "customer_contact_id",
                table: "service_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reopened_reason",
                table: "service_requests",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_customer_contact_id",
                table: "service_requests",
                column: "customer_contact_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_customer_id_customer_contact_id",
                table: "service_requests",
                columns: new[] { "customer_id", "customer_contact_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_service_requests_customer_contacts_customer_id_customer_con~",
                table: "service_requests",
                columns: new[] { "customer_id", "customer_contact_id" },
                principalTable: "customer_contacts",
                principalColumns: new[] { "customer_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_service_requests_customer_contacts_customer_id_customer_con~",
                table: "service_requests");

            migrationBuilder.DropIndex(
                name: "IX_service_requests_customer_contact_id",
                table: "service_requests");

            migrationBuilder.DropIndex(
                name: "IX_service_requests_customer_id_customer_contact_id",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "closed_reason",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "customer_contact_id",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "reopened_reason",
                table: "service_requests");
        }
    }
}
