using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class EquipmentMigrationUpgradeTests
{
    private const string PreviousMigration = "20261216152423_S22AssetStatusOutOfService";
    private const string EquipmentMigration = "20261216154702_S23EquipmentPersistence";

    [PostgresFact]
    public async Task Upgrade_from_r53_preserves_equipment_data_and_rolls_back()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);

        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var rootCategoryId = Guid.NewGuid();
        var childCategoryId = Guid.NewGuid();
        var modelId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var requestId = Guid.NewGuid();

        await InsertBranchUserCustomerAsync(context, branchId, userId, customerId);

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ({rootCategoryId}, NULL, 'S23-UPG-ROOT', 'Root', true),
                    ({childCategoryId}, {rootCategoryId}, 'S23-UPG-CHILD', 'Child', true);

             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications, is_active)
             VALUES ({modelId}, {childCategoryId}, 'Acme', 'Legacy Model', NULL, true);

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, {modelId}, 'Legacy Asset', 'Acme', 'Legacy Model', 'S23-UPG-SN-1', NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
             VALUES ({requestId}, 'S23-UPG-REQ-1', {customerId}, {assetId}, {branchId}, 'Legacy request', 'Normal', 'New', {userId}, now(), now());
             """);

        await migrator.MigrateAsync(EquipmentMigration);

        var categoryState = await context.Database
            .SqlQuery<string>(
                $"""
                 SELECT code || ':' || name || ':' || is_active::text AS "Value"
                 FROM equipment_categories WHERE id = {childCategoryId}
                 """)
            .SingleAsync();
        Assert.Equal("S23-UPG-CHILD:Child:true", categoryState);

        var modelState = await context.Database
            .SqlQuery<string>(
                $"""
                 SELECT manufacturer || ':' || model_name || ':' || category_id::text || ':' || is_active::text AS "Value"
                 FROM equipment_models WHERE id = {modelId}
                 """)
            .SingleAsync();
        Assert.Equal("Acme:Legacy Model:" + childCategoryId + ":true", modelState);

        await using (var ef = database.CreateContext())
        {
            var asset = await ef.Assets.AsNoTracking().SingleAsync(item => item.Id == assetId);
            Assert.Equal(modelId, asset.EquipmentModelId);
            Assert.Equal(customerId, asset.CustomerId);
            Assert.Null(asset.InventoryNumber);
            Assert.Null(asset.ArchivedAt);
            Assert.Null(asset.ArchivedBy);
            Assert.Null(asset.ArchiveReason);
            Assert.False(asset.IsArchived);
            Assert.Equal(ServiceFlow.Domain.Operations.AssetStatus.Active, asset.Status);
        }

        var requestPair = await context.Database
            .SqlQuery<string>(
                $"""
                 SELECT customer_id::text || ':' || asset_id::text AS "Value"
                 FROM service_requests WHERE id = {requestId}
                 """)
            .SingleAsync();
        Assert.Equal(customerId + ":" + assetId, requestPair);

        var newAssetColumns = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                """)
            .SingleAsync();
        Assert.Equal(4, newAssetColumns);

        var newIndexes = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname IN (
                      'ux_equipment_categories_code',
                      'ux_assets_inventory_number',
                      'IX_assets_equipment_model_id',
                      'IX_assets_archived_by')
                """)
            .SingleAsync();
        Assert.Equal(4, newIndexes);

        var duplicateCategoryException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, 'S23-UPG-ROOT', 'Duplicate')
                 """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateCategoryException.SqlState);

        var mismatchException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
                 VALUES ({Guid.NewGuid()}, 'S23-UPG-REQ-2', {customerId}, {Guid.NewGuid()}, {branchId}, 'Missing asset', 'Normal', 'New', {userId}, now(), now())
                 """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, mismatchException.SqlState);

        await migrator.MigrateAsync(PreviousMigration);

        var appliedAfterDown = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(PreviousMigration, appliedAfterDown[^1]);
        Assert.DoesNotContain(EquipmentMigration, appliedAfterDown);

        var removedColumns = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                """)
            .SingleAsync();
        Assert.Equal(0, removedColumns);

        var oldSingleFk = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal(1, oldSingleFk);

        var compositeFk = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_customer_id_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal(0, compositeFk);

        var preservedCounts = await context.Database
            .SqlQueryRaw<string>("""
                SELECT
                    (SELECT count(*)::int FROM equipment_categories)::text || ':' ||
                    (SELECT count(*)::int FROM equipment_models)::text || ':' ||
                    (SELECT count(*)::int FROM assets)::text || ':' ||
                    (SELECT count(*)::int FROM service_requests)::text AS "Value"
                """)
            .SingleAsync();
        Assert.Equal("2:1:1:1", preservedCounts);

        var preservedAssetModel = await context.Database
            .SqlQuery<Guid>($"SELECT equipment_model_id AS \"Value\" FROM assets WHERE id = {assetId}")
            .SingleAsync();
        Assert.Equal(modelId, preservedAssetModel);
    }

    [PostgresFact]
    public async Task Upgrade_rejects_duplicate_category_code_without_partial_apply()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ({Guid.NewGuid()}, NULL, 'S23-DUP', 'First', true),
                    ({Guid.NewGuid()}, NULL, 'S23-DUP', 'Second', true)
             """);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(EquipmentMigration));
        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception);
        Assert.NotNull(postgresException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgresException!.SqlState);

        await using var verification = database.CreateContext();
        var applied = (await verification.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(PreviousMigration, applied[^1]);
        Assert.DoesNotContain(EquipmentMigration, applied);

        var newColumns = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                """)
            .SingleAsync();
        Assert.Equal(0, newColumns);

        var categoryCount = await verification.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM equipment_categories")
            .SingleAsync();
        Assert.Equal(2, categoryCount);
    }

    [PostgresFact]
    public async Task Upgrade_rejects_mismatched_service_request_asset_pair_without_partial_apply()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);

        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var assetA = Guid.NewGuid();
        var assetB = Guid.NewGuid();

        await InsertBranchUserCustomerAsync(context, branchId, userId, customerA);
        var emailB = customerB.ToString("N") + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerB}, {branchId}, 'Customer B', 'Owner', '+1', {emailB}, 'Address', 'company', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetA}, {customerA}, NULL, 'Asset A', 'Acme', 'A', 'S23-MIS-A', NULL, NULL, 'HQ', '', 'ACTIVE', now()),
                    ({assetB}, {customerB}, NULL, 'Asset B', 'Acme', 'B', 'S23-MIS-B', NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
             VALUES ({Guid.NewGuid()}, 'S23-MIS-REQ', {customerA}, {assetB}, {branchId}, 'Mismatch', 'Normal', 'New', {userId}, now(), now());
             """);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(EquipmentMigration));
        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception);
        Assert.NotNull(postgresException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgresException!.SqlState);

        await using var verification = database.CreateContext();
        var applied = (await verification.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(PreviousMigration, applied[^1]);
        Assert.DoesNotContain(EquipmentMigration, applied);

        var newColumns = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                """)
            .SingleAsync();
        Assert.Equal(0, newColumns);

        var oldSingleFk = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal(1, oldSingleFk);

        var compositeFk = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_customer_id_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal(0, compositeFk);

        var requestCount = await verification.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM service_requests")
            .SingleAsync();
        Assert.Equal(1, requestCount);
    }

    [PostgresFact]
    public async Task Upgrade_rejects_existing_whitespace_values_in_preflight_without_partial_apply()
    {
        var regularSpaces = "   ";
        var unicodeSpaces = "\u00A0\u2003";
        var mixedSpaces = "\u2003\t\u3000";
        const string categoryMessage = "Blank equipment_categories code or name prevents CHECK constraint creation.";
        const string modelMessage = "Blank equipment_models manufacturer or model_name prevents CHECK constraint creation.";

        await AssertBlankRejectedAsync(async context =>
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, {regularSpaces}, 'Valid name')
                 """);
        }, categoryMessage);

        await AssertBlankRejectedAsync(async context =>
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, 'S23-BLANK-NAME', {unicodeSpaces})
                 """);
        }, categoryMessage);

        await AssertBlankRejectedAsync(async context =>
        {
            var categoryId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({categoryId}, NULL, 'S23-BLANK-MODEL-A', 'Valid category');

                 INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
                 VALUES ({Guid.NewGuid()}, {categoryId}, {mixedSpaces}, 'Model A', NULL)
                 """);
        }, modelMessage);

        await AssertBlankRejectedAsync(async context =>
        {
            var categoryId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({categoryId}, NULL, 'S23-BLANK-MODEL-B', 'Valid category');

                 INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
                 VALUES ({Guid.NewGuid()}, {categoryId}, 'Acme', {unicodeSpaces}, NULL)
                 """);
        }, modelMessage);
    }

    private static async Task AssertBlankRejectedAsync(
        Func<ServiceFlowDbContext, Task> seed,
        string expectedMessage)
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(PreviousMigration);
        await seed(context);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(EquipmentMigration));
        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception);
        Assert.NotNull(postgresException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresException!.SqlState);
        Assert.Contains(expectedMessage, postgresException.MessageText, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        var applied = (await verification.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(PreviousMigration, applied[^1]);
        Assert.DoesNotContain(EquipmentMigration, applied);

        var newAssetColumns = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                """)
            .SingleAsync();
        Assert.Equal(0, newAssetColumns);

        var newConstraints = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname IN (
                    'ck_equipment_categories_code_not_empty',
                    'ck_equipment_categories_name_not_empty',
                    'ck_equipment_models_manufacturer_not_empty',
                    'ck_equipment_models_model_name_not_empty',
                    'AK_assets_customer_id_id')
                """)
            .SingleAsync();
        Assert.Equal(0, newConstraints);

        var newIndexes = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname IN ('ux_equipment_categories_code', 'ux_assets_inventory_number')
                """)
            .SingleAsync();
        Assert.Equal(0, newIndexes);
    }

    private static async Task InsertBranchUserCustomerAsync(
        ServiceFlowDbContext context,
        Guid branchId,
        Guid userId,
        Guid customerId)
    {
        var email = userId.ToString("N") + "@test";
        var customerEmail = customerId.ToString("N") + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, 'S23-MIG', 'S23 Migration Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {email}, {email.ToUpperInvariant()}, {userId.ToString("N")}, {userId.ToString("N").ToUpperInvariant()}, false, false, false, true, 0, 'S23 Migration User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Migration Customer', 'Owner', '+1', {customerEmail}, 'Address', 'company', 'ACTIVE', now(), now())
             """);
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
