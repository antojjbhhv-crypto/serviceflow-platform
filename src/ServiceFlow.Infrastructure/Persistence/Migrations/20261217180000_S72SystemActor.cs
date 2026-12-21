using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ServiceFlow.Infrastructure.Persistence;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ServiceFlowDbContext))]
    [Migration("20261217180000_S72SystemActor")]
    public partial class S72SystemActor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dedicated persisted system actor: no branch, no password hash, no roles.
            // It cannot sign in through Identity; trusted internal commands reference it
            // as cancelled_by. ServiceFlow.Domain.Operations.SystemActor.UserId must match.
            migrationBuilder.Sql(
                """
                INSERT INTO users (
                    id, branch_id, email, normalized_email, user_name, normalized_user_name,
                    email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                    access_failed_count, password_hash, security_stamp, concurrency_stamp,
                    full_name, status, created_at, updated_at)
                VALUES (
                    '00000000-0000-0000-0000-000000000001', NULL,
                    'system@serviceflow.local', 'SYSTEM@SERVICEFLOW.LOCAL',
                    'system', 'SYSTEM',
                    true, false, false, true,
                    0, NULL, NULL, 'system-actor',
                    'ServiceFlow System', 'ACTIVE', now(), now())
                ON CONFLICT (id) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM users
                WHERE id = '00000000-0000-0000-0000-000000000001'
                  AND NOT EXISTS (
                      SELECT 1 FROM work_orders WHERE cancelled_by = '00000000-0000-0000-0000-000000000001');
                """);
        }
    }
}
