using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class AssetMigrationUpgradeTests
{
    private const string PreviousMigration = "20261216103210_S21UnicodeWhitespaceNameCheck";
    private const string AssetStatusMigration = "20261216152423_S22AssetStatusOutOfService";

    [PostgresFact]
    public async Task Upgrade_converts_legacy_asset_statuses_to_uppercase_and_enforces_check()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);

        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var activeAssetId = Guid.NewGuid();
        var retiredAssetId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, 'S22-UPG', 'Asset Upgrade Branch', 'UTC', true, now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Asset Upgrade Customer', 'Owner', '+1', 'asset-upg@test', 'Address', 'company', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({activeAssetId}, {customerId}, NULL, 'Legacy Active Asset', 'Acme', 'M1', 'S22-SN-ACTIVE', NULL, NULL, 'HQ', '', 'Active', now()),
                    ({retiredAssetId}, {customerId}, NULL, 'Legacy Retired Asset', 'Acme', 'M2', 'S22-SN-RETIRED', NULL, NULL, 'HQ', '', 'Retired', now());
             """);

        await migrator.MigrateAsync(AssetStatusMigration);

        var stored = await context.Database
            .SqlQuery<string>(
                $"""
                 SELECT string_agg(status, ',' ORDER BY serial_number) AS "Value"
                 FROM assets WHERE customer_id = {customerId}
                 """)
            .SingleAsync();
        Assert.Equal("ACTIVE,RETIRED", stored);

        var checkDefinition = await context.Database
            .SqlQueryRaw<string>(
                """
                SELECT pg_get_constraintdef(oid) AS "Value"
                FROM pg_constraint
                WHERE conrelid = 'public.assets'::regclass
                  AND conname = 'ck_assets_status'
                  AND contype = 'c'
                """)
            .SingleAsync();
        Assert.Contains("OUT_OF_SERVICE", checkDefinition, StringComparison.Ordinal);

        var activeStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM assets WHERE id = {activeAssetId}")
            .SingleAsync();
        var retiredStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM assets WHERE id = {retiredAssetId}")
            .SingleAsync();
        Assert.Equal("ACTIVE", activeStatus);
        Assert.Equal("RETIRED", retiredStatus);

        var outOfServiceAssetId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({outOfServiceAssetId}, {customerId}, NULL, 'Out Of Service Asset', 'Acme', 'M3', 'S22-SN-OOS', NULL, NULL, 'HQ', '', 'OUT_OF_SERVICE', now())
             """);

        var outOfServiceStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM assets WHERE id = {outOfServiceAssetId}")
            .SingleAsync();
        Assert.Equal("OUT_OF_SERVICE", outOfServiceStatus);

        var invalidStatusException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
                 VALUES ({Guid.NewGuid()}, {customerId}, NULL, 'Invalid Status Asset', 'Acme', 'M4', 'S22-SN-BAD', NULL, NULL, 'HQ', '', 'Active', now())
                 """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidStatusException.SqlState);
        Assert.Equal("ck_assets_status", invalidStatusException.ConstraintName);
    }

    [PostgresFact]
    public async Task Upgrade_rejects_unknown_asset_status_without_partial_apply()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);

        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var validAssetId = Guid.NewGuid();
        var unknownAssetId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, 'S22-BAD', 'Asset Bad Branch', 'UTC', true, now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Asset Bad Customer', 'Owner', '+1', 'asset-bad@test', 'Address', 'company', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({validAssetId}, {customerId}, NULL, 'Legacy Active Asset', 'Acme', 'M1', 'S22-BAD-ACTIVE', NULL, NULL, 'HQ', '', 'Active', now()),
                    ({unknownAssetId}, {customerId}, NULL, 'Unknown Status Asset', 'Acme', 'M2', 'S22-BAD-UNKNOWN', NULL, NULL, 'HQ', '', 'Archived', now());
             """);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(AssetStatusMigration));

        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception);
        Assert.NotNull(postgresException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresException!.SqlState);

        await using var verification = database.CreateContext();
        var applied = (await verification.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(PreviousMigration, applied[^1]);
        Assert.DoesNotContain(AssetStatusMigration, applied);

        var stored = await verification.Database
            .SqlQuery<string>(
                $"""
                 SELECT string_agg(status, ',' ORDER BY serial_number) AS "Value"
                 FROM assets WHERE customer_id = {customerId}
                 """)
            .SingleAsync();
        Assert.Equal("Active,Archived", stored);

        var constraintExists = await verification.Database
            .SqlQueryRaw<bool>(
                """
                SELECT EXISTS (
                    SELECT 1 FROM pg_constraint
                    WHERE conrelid = 'public.assets'::regclass
                      AND conname = 'ck_assets_status'
                      AND contype = 'c'
                ) AS "Value"
                """)
            .SingleAsync();
        Assert.False(constraintExists);
    }

    private static PostgresException? FindPostgresException(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is PostgresException postgres)
            {
                return postgres;
            }

            if (exception is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    var found = FindPostgresException(inner);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                return null;
            }

            exception = exception.InnerException;
        }

        return null;
    }
}
