using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

public partial class AddClientIdempotencyRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "client_idempotency_records",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                scope_kind = table.Column<string>(type: "text", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                method = table.Column<string>(type: "text", nullable: false),
                endpoint = table.Column<string>(type: "text", nullable: false),
                key_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                response_status = table.Column<int>(type: "integer", nullable: false),
                response_body = table.Column<byte[]>(type: "bytea", nullable: false),
                response_headers = table.Column<string>(type: "jsonb", nullable: false),
                resource_type = table.Column<string>(type: "text", nullable: true),
                resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_idempotency_records", x => x.id);
                table.CheckConstraint(
                    "ck_client_idempotency_records_scope_branch",
                    "((scope_kind = 'BRANCH' AND branch_id IS NOT NULL) OR (scope_kind = 'GLOBAL' AND branch_id IS NULL))");
                table.CheckConstraint("ck_client_idempotency_records_method", "method = 'POST'");
                table.CheckConstraint("ck_client_idempotency_records_key_hash", "octet_length(key_hash) = 32");
                table.CheckConstraint("ck_client_idempotency_records_fingerprint", "octet_length(fingerprint) = 32");
                table.CheckConstraint("ck_client_idempotency_records_response_status", "response_status BETWEEN 200 AND 299");
                table.CheckConstraint("ck_client_idempotency_records_response_body", "octet_length(response_body) <= 65536");
                table.CheckConstraint("ck_client_idempotency_records_response_headers", "jsonb_typeof(response_headers) = 'array'");
                table.CheckConstraint("ck_client_idempotency_records_endpoint", "octet_length(endpoint) BETWEEN 1 AND 2048");
                table.CheckConstraint("ck_client_idempotency_records_expires_at", "expires_at = created_at + interval '168 hours'");
                table.CheckConstraint("ck_client_idempotency_records_resource_pair", "(resource_type IS NULL) = (resource_id IS NULL)");
                table.ForeignKey(
                    name: "FK_client_idempotency_records_branches_branch_id",
                    column: x => x.branch_id,
                    principalTable: "branches",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_idempotency_records_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_client_idempotency_records_expires_at",
            table: "client_idempotency_records",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ux_client_idempotency_records_branch",
            table: "client_idempotency_records",
            columns: new[] { "user_id", "branch_id", "method", "endpoint", "key_hash" },
            unique: true,
            filter: "scope_kind = 'BRANCH'");

        migrationBuilder.CreateIndex(
            name: "ux_client_idempotency_records_global",
            table: "client_idempotency_records",
            columns: new[] { "user_id", "method", "endpoint", "key_hash" },
            unique: true,
            filter: "scope_kind = 'GLOBAL'");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "client_idempotency_records");
    }
}
