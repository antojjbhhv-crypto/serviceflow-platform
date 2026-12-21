using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class EquipmentPersistenceTests
{
    [PostgresFact]
    public async Task Equipment_and_asset_schema_has_S23_columns_constraints_and_foreign_keys()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var assetColumns = await context.Database
            .SqlQueryRaw<string>("""
                SELECT column_name AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                """)
            .ToListAsync();

        Assert.Contains("inventory_number", assetColumns);
        Assert.Contains("archived_at", assetColumns);
        Assert.Contains("archived_by", assetColumns);
        Assert.Contains("archive_reason", assetColumns);

        var nullableAssetColumns = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'assets'
                  AND column_name IN ('inventory_number', 'archived_at', 'archived_by', 'archive_reason')
                  AND is_nullable = 'YES'
                """)
            .SingleAsync();
        Assert.Equal(4, nullableAssetColumns);

        var categoryChecks = await context.Database
            .SqlQueryRaw<string>("""
                SELECT conname AS "Value"
                FROM pg_constraint
                WHERE conrelid = 'public.equipment_categories'::regclass AND contype = 'c'
                """)
            .ToListAsync();
        Assert.Contains("ck_equipment_categories_code_not_empty", categoryChecks);
        Assert.Contains("ck_equipment_categories_name_not_empty", categoryChecks);

        var modelChecks = await context.Database
            .SqlQueryRaw<string>("""
                SELECT conname AS "Value"
                FROM pg_constraint
                WHERE conrelid = 'public.equipment_models'::regclass AND contype = 'c'
                """)
            .ToListAsync();
        Assert.Contains("ck_equipment_models_manufacturer_not_empty", modelChecks);
        Assert.Contains("ck_equipment_models_model_name_not_empty", modelChecks);

        var uniqueIndexes = await context.Database
            .SqlQueryRaw<string>("""
                SELECT indexdef AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname IN (
                      'ux_equipment_categories_code',
                      'IX_equipment_models_manufacturer_model_name',
                      'ux_assets_inventory_number')
                ORDER BY indexname
                """)
            .ToListAsync();
        Assert.Equal(3, uniqueIndexes.Count);
        Assert.All(uniqueIndexes, definition => Assert.Contains("UNIQUE", definition, StringComparison.OrdinalIgnoreCase));

        var assetIndexes = await context.Database
            .SqlQueryRaw<string>("""
                SELECT indexname AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public' AND tablename = 'assets'
                """)
            .ToListAsync();
        Assert.Contains("IX_assets_customer_id", assetIndexes);
        Assert.Contains("IX_assets_equipment_model_id", assetIndexes);
        Assert.Contains("IX_assets_archived_by", assetIndexes);
        Assert.Contains("ux_assets_inventory_number", assetIndexes);

        var alternateKeyColumns = await context.Database
            .SqlQueryRaw<string>("""
                SELECT string_agg(attribute.attname, ',' ORDER BY key_column.ord) AS "Value"
                FROM pg_constraint AS constraint_row
                CROSS JOIN LATERAL unnest(constraint_row.conkey) WITH ORDINALITY AS key_column(attnum, ord)
                JOIN pg_attribute AS attribute
                  ON attribute.attrelid = constraint_row.conrelid
                 AND attribute.attnum = key_column.attnum
                WHERE constraint_row.conrelid = 'public.assets'::regclass
                  AND constraint_row.conname = 'AK_assets_customer_id_id'
                  AND constraint_row.contype = 'u'
                """)
            .SingleAsync();
        Assert.Equal("customer_id,id", alternateKeyColumns);

        var foreignKeys = await context.Database
            .SqlQueryRaw<string>("""
                SELECT constraint_row.conname || ':' || constraint_row.confrelid::regclass::text || ':' || constraint_row.confdeltype::text AS "Value"
                FROM pg_constraint AS constraint_row
                WHERE constraint_row.contype = 'f'
                  AND constraint_row.conname IN (
                      'FK_equipment_categories_equipment_categories_parent_id',
                      'FK_equipment_models_equipment_categories_category_id',
                      'FK_assets_equipment_models_equipment_model_id',
                      'FK_assets_users_archived_by',
                      'FK_service_requests_assets_customer_id_asset_id')
                """)
            .ToListAsync();
        Assert.Contains("FK_equipment_categories_equipment_categories_parent_id:equipment_categories:r", foreignKeys);
        Assert.Contains("FK_equipment_models_equipment_categories_category_id:equipment_categories:r", foreignKeys);
        Assert.Contains("FK_assets_equipment_models_equipment_model_id:equipment_models:r", foreignKeys);
        Assert.Contains("FK_assets_users_archived_by:users:r", foreignKeys);
        Assert.Contains("FK_service_requests_assets_customer_id_asset_id:assets:r", foreignKeys);

        var oldSingleAssetFk = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal(0, oldSingleAssetFk);

        var compositeDefinition = await context.Database
            .SqlQueryRaw<string>("""
                SELECT pg_get_constraintdef(oid) AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_service_requests_assets_customer_id_asset_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Contains("FOREIGN KEY (customer_id, asset_id) REFERENCES assets(customer_id, id)", compositeDefinition, StringComparison.Ordinal);
        Assert.Contains("ON DELETE RESTRICT", compositeDefinition, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Equipment_catalog_checks_and_unique_constraints_reject_invalid_rows()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var rootId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name)
             VALUES ({rootId}, NULL, 'S23-ROOT', 'Root category')
             """);

        var rootActive = await context.Database
            .SqlQuery<bool>($"SELECT is_active AS \"Value\" FROM equipment_categories WHERE id = {rootId}")
            .SingleAsync();
        Assert.True(rootActive);

        var duplicateCodeException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, 'S23-ROOT', 'Duplicate code')
                 """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateCodeException.SqlState);
        Assert.Equal("ux_equipment_categories_code", duplicateCodeException.ConstraintName);

        var blankCode = "\u00A0\u2003";
        var blankCodeException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, {blankCode}, 'Blank code')
                 """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankCodeException.SqlState);
        Assert.Equal("ck_equipment_categories_code_not_empty", blankCodeException.ConstraintName);

        var blankNameException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_categories (id, parent_id, code, name)
                 VALUES ({Guid.NewGuid()}, NULL, 'S23-BLANK-NAME', {blankCode})
                 """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankNameException.SqlState);
        Assert.Equal("ck_equipment_categories_name_not_empty", blankNameException.ConstraintName);

        var childId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name)
             VALUES ({childId}, {rootId}, 'S23-CHILD', 'Child category')
             """);

        var deleteCategoryWithChildException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM equipment_categories WHERE id = {rootId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteCategoryWithChildException.SqlState);

        var modelId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
             VALUES ({modelId}, {childId}, 'Acme', 'Model-1', NULL)
             """);

        var modelActive = await context.Database
            .SqlQuery<bool>($"SELECT is_active AS \"Value\" FROM equipment_models WHERE id = {modelId}")
            .SingleAsync();
        Assert.True(modelActive);

        var duplicateModelException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
                 VALUES ({Guid.NewGuid()}, {rootId}, 'Acme', 'Model-1', NULL)
                 """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateModelException.SqlState);
        Assert.Equal("IX_equipment_models_manufacturer_model_name", duplicateModelException.ConstraintName);

        var blankManufacturerException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
                 VALUES ({Guid.NewGuid()}, {childId}, {blankCode}, 'Model-2', NULL)
                 """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankManufacturerException.SqlState);
        Assert.Equal("ck_equipment_models_manufacturer_not_empty", blankManufacturerException.ConstraintName);

        var blankModelNameException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
                 VALUES ({Guid.NewGuid()}, {childId}, 'Other', {blankCode}, NULL)
                 """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blankModelNameException.SqlState);
        Assert.Equal("ck_equipment_models_model_name_not_empty", blankModelNameException.ConstraintName);

        var deleteCategoryWithModelException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM equipment_categories WHERE id = {childId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteCategoryWithModelException.SqlState);
    }

    [PostgresFact]
    public async Task Asset_inventory_archive_fields_and_model_reference_roundtrip()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S23-A");
        var userId = await InsertUserAsync(context, "s23-asset");
        var customerId = Guid.NewGuid();
        await InsertCustomerAsync(context, customerId, branchId, "Asset Customer");
        var categoryId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name)
             VALUES ({categoryId}, NULL, 'S23-ASSET-CAT', 'Asset Category')
             """);
        var modelId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications)
             VALUES ({modelId}, {categoryId}, 'Acme', 'Asset Model', NULL)
             """);

        var firstAssetId = Guid.NewGuid();
        var secondAssetId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({firstAssetId}, {customerId}, {modelId}, 'First Asset', 'Acme', 'Asset Model', 'S23-SN-1', NULL, NULL, 'HQ', '', 'ACTIVE', now()),
                    ({secondAssetId}, {customerId}, NULL, 'Second Asset', 'Acme', 'Asset Model', 'S23-SN-2', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);

        var multipleNullInventory = await context.Database
            .SqlQuery<int>(
                $"""
                 SELECT count(*)::int AS "Value"
                 FROM assets
                 WHERE customer_id = {customerId} AND inventory_number IS NULL
                 """)
            .SingleAsync();
        Assert.Equal(2, multipleNullInventory);

        var archivedAt = new DateTimeOffset(2026, 12, 16, 13, 0, 0, TimeSpan.Zero);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             UPDATE assets
             SET inventory_number = 'INV-S23-1', archived_at = {archivedAt}, archived_by = {userId}, archive_reason = 'Asset archive reason'
             WHERE id = {firstAssetId}
             """);

        var duplicateInventoryException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE assets SET inventory_number = 'INV-S23-1' WHERE id = {secondAssetId}
                 """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateInventoryException.SqlState);
        Assert.Equal("ux_assets_inventory_number", duplicateInventoryException.ConstraintName);

        await using (var read = database.CreateContext())
        {
            var asset = await read.Assets.AsNoTracking().SingleAsync(item => item.Id == firstAssetId);
            Assert.Equal("INV-S23-1", asset.InventoryNumber);
            Assert.Equal(modelId, asset.EquipmentModelId);
            Assert.Equal(archivedAt, asset.ArchivedAt);
            Assert.Equal(userId, asset.ArchivedBy);
            Assert.Equal("Asset archive reason", asset.ArchiveReason);
            Assert.True(asset.IsArchived);
            Assert.Equal(AssetStatus.Active, asset.Status);
        }

        await using (var write = database.CreateContext())
        {
            var created = Asset.Create(
                customerId,
                modelId,
                "EF Asset",
                "Acme",
                "Asset Model",
                "S23-SN-EF",
                null,
                null,
                "HQ",
                "");
            write.Assets.Add(created);
            await write.SaveChangesAsync();

            var loaded = await write.Assets.AsNoTracking().SingleAsync(item => item.Id == created.Id);
            Assert.Null(loaded.InventoryNumber);
            Assert.False(loaded.IsArchived);
            Assert.Null(loaded.ArchivedAt);
            Assert.Null(loaded.ArchivedBy);
            Assert.Null(loaded.ArchiveReason);
            Assert.Equal(modelId, loaded.EquipmentModelId);
        }

        var deleteUserException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM users WHERE id = {userId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteUserException.SqlState);

        var unknownUserException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE assets SET archived_by = {Guid.NewGuid()} WHERE id = {firstAssetId}"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, unknownUserException.SqlState);

        var deleteModelException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM equipment_models WHERE id = {modelId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteModelException.SqlState);

        var missingModelException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE assets SET equipment_model_id = {Guid.NewGuid()} WHERE id = {secondAssetId}
                 """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missingModelException.SqlState);
    }

    [PostgresFact]
    public async Task Service_request_customer_asset_pair_is_enforced_by_composite_fk()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S23-REQ");
        var userId = await InsertUserAsync(context, "s23-request");
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        await InsertCustomerAsync(context, customerA, branchId, "Customer A");
        await InsertCustomerAsync(context, customerB, branchId, "Customer B");

        var assetA = Guid.NewGuid();
        var assetB = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetA}, {customerA}, NULL, 'Asset A', 'Acme', 'A', 'S23-REQ-A', NULL, NULL, 'HQ', '', 'ACTIVE', now()),
                    ({assetB}, {customerB}, NULL, 'Asset B', 'Acme', 'B', 'S23-REQ-B', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);

        var mismatchException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
                 VALUES ({Guid.NewGuid()}, 'S23-REQ-MISMATCH', {customerA}, {assetB}, {branchId}, 'Mismatch', 'Normal', 'New', {userId}, now(), now())
                 """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, mismatchException.SqlState);
        Assert.Equal("FK_service_requests_assets_customer_id_asset_id", mismatchException.ConstraintName);

        var requestId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
             VALUES ({requestId}, 'S23-REQ-VALID', {customerA}, {assetA}, {branchId}, 'Valid pair', 'Normal', 'New', {userId}, now(), now())
             """);

        var deleteAssetException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM assets WHERE id = {assetA}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteAssetException.SqlState);

        var deleteCustomerException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM customers WHERE id = {customerA}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteCustomerException.SqlState);
    }

    private static async Task<Guid> InsertBranchAsync(ServiceFlowDbContext context, string code)
    {
        var branchId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {code}, {code}, 'UTC', true, now())
             """);
        return branchId;
    }

    private static async Task<Guid> InsertUserAsync(ServiceFlowDbContext context, string suffix)
    {
        var userId = Guid.NewGuid();
        var email = suffix + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {email}, {email.ToUpperInvariant()}, {suffix}, {suffix.ToUpperInvariant()}, false, false, false, true, 0, 'S23 User', 'ACTIVE', now(), now())
             """);
        return userId;
    }

    private static async Task InsertCustomerAsync(
        ServiceFlowDbContext context,
        Guid customerId,
        Guid branchId,
        string name)
    {
        var email = customerId.ToString("N") + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, {name}, 'Owner', '+1', {email}, 'Address', 'company', 'ACTIVE', now(), now())
             """);
    }
}
