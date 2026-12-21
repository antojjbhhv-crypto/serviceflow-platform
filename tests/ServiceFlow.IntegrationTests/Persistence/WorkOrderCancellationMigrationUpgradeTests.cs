using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class WorkOrderCancellationMigrationUpgradeTests
{
    private const string PreviousMigration = "20261217133719_S32ServiceRequestContactReasons";
    private const string CancellationMigration = "20261217175600_S71WorkOrderCancellationMetadata";

    [PostgresFact]
    public async Task S71_migration_blocks_on_historical_cancelled_rows_without_partial_apply()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousMigration);

        var actor = await SeedParentEntitiesAsync(context);
        var cancelledOrderId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, cancellation_reason, created_at, updated_at)
             VALUES ({cancelledOrderId}, 'WO-LEGACY-CANCELLED', {actor.RequestId}, NULL, '', 'Cancelled', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', 'legacy cancellation', now(), now());
             """);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(CancellationMigration));
        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception!);
        Assert.NotNull(postgresException);
        Assert.Contains("historical Cancelled rows", postgresException!.MessageText, StringComparison.Ordinal);
        Assert.Equal(PostgresErrorCodes.RaiseException, postgresException.SqlState);

        var migrationApplied = await context.Database
            .SqlQueryRaw<bool>(
                """
                SELECT EXISTS (
                    SELECT 1 FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261217175600_S71WorkOrderCancellationMetadata') AS "Value"
                """)
            .SingleAsync();
        Assert.False(migrationApplied);

        var oldColumnStillPresent = await context.Database
            .SqlQueryRaw<bool>(
                """
                SELECT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'work_orders'
                      AND column_name = 'cancellation_reason') AS "Value"
                """)
            .SingleAsync();
        Assert.True(oldColumnStillPresent);

        var newColumnsPresent = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'work_orders'
                  AND column_name IN ('cancel_initiator', 'cancel_reason_code', 'cancelled_by', 'cancelled_at')
                """)
            .SingleAsync();
        Assert.Equal(0, newColumnsPresent);

        // The historical row itself was not modified by the aborted migration.
        var reason = await context.Database
            .SqlQuery<string>($"""SELECT cancellation_reason AS "Value" FROM work_orders WHERE id = {cancelledOrderId}""")
            .SingleAsync();
        Assert.Equal("legacy cancellation", reason);
    }

    [PostgresFact]
    public async Task S71_migration_upgrades_clean_r66_data_and_rolls_back()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousMigration);

        var actor = await SeedParentEntitiesAsync(context);
        var draftOrderId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, cancellation_reason, created_at, updated_at)
             VALUES ({draftOrderId}, 'WO-LEGACY-DRAFT', {actor.RequestId}, NULL, '', 'Draft', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', '', now(), now());
             """);

        await migrator.MigrateAsync(CancellationMigration);

        var columns = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'work_orders'
                  AND column_name IN ('cancel_reason', 'cancel_initiator', 'cancel_reason_code', 'cancelled_by', 'cancelled_at')
                """)
            .SingleAsync();
        Assert.Equal(5, columns);

        var oldColumnGone = await context.Database
            .SqlQueryRaw<bool>(
                """
                SELECT NOT EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'work_orders'
                      AND column_name = 'cancellation_reason') AS "Value"
                """)
            .SingleAsync();
        Assert.True(oldColumnGone);

        var draftMetadata = await context.Database
            .SqlQuery<string>(
                $"""
                 SELECT coalesce(cancel_reason, '<null>') || '|' || coalesce(cancel_initiator, '<null>') || '|' ||
                        coalesce(cancel_reason_code, '<null>') || '|' || coalesce(cancelled_by::text, '<null>') || '|' ||
                        coalesce(cancelled_at::text, '<null>') AS "Value"
                 FROM work_orders WHERE id = {draftOrderId}
                 """)
            .SingleAsync();
        Assert.Equal("<null>|<null>|<null>|<null>|<null>", draftMetadata);

        await migrator.MigrateAsync(PreviousMigration);

        var columnsAfterDown = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'work_orders'
                  AND column_name IN ('cancel_initiator', 'cancel_reason_code', 'cancelled_by', 'cancelled_at')
                """)
            .SingleAsync();
        Assert.Equal(0, columnsAfterDown);

        var legacyReason = await context.Database
            .SqlQuery<string>(
                $"""SELECT cancellation_reason AS "Value" FROM work_orders WHERE id = {draftOrderId}""")
            .SingleAsync();
        Assert.Equal(string.Empty, legacyReason);

        var oldColumnNullable = await context.Database
            .SqlQueryRaw<string>(
                """
                SELECT is_nullable AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'work_orders'
                  AND column_name = 'cancellation_reason'
                """)
            .SingleAsync();
        Assert.Equal("NO", oldColumnNullable);
    }

    private static PostgresException? FindPostgresException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException)
            {
                return postgresException;
            }
        }

        return null;
    }

    private static async Task<(Guid RequestId, Guid UserId)> SeedParentEntitiesAsync(ServiceFlowDbContext context)
    {
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var unique = requestId.ToString("N");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"S71-" + unique[..8]}, 'S71 Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {"s71-" + unique + "@test"}, {"S71-" + unique + "@TEST"}, {"s71-" + unique}, {"S71-" + unique}, false, false, false, true, 0, 'S71 User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'S71 Customer', 'Owner', '+1', 's71@test', 'Address', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'S71 Asset', 'Acme', 'M1', {"SN-" + unique}, NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-" + unique[..10]}, {customerId}, {assetId}, {branchId}, 'S71 request', 'Normal', 'Accepted', {userId}, NULL, now(), now(), NULL);
             """);

        return (requestId, userId);
    }
}
