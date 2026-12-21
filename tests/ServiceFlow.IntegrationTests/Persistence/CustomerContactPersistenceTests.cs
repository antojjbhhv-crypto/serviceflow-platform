using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class CustomerContactPersistenceTests
{
    [PostgresFact]
    public async Task Customer_contacts_schema_has_ER_columns_unique_and_partial_unique()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var columns = await context.Database
            .SqlQueryRaw<string>("""
                SELECT column_name AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customer_contacts'
                """)
            .ToListAsync();

        Assert.Contains("status", columns);

        var statusColumn = await context.Database
            .SqlQueryRaw<string>("""
                SELECT is_nullable || ':' || coalesce(column_default, '') AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customer_contacts' AND column_name = 'status'
                """)
            .SingleAsync();
        Assert.Equal("NO:'ACTIVE'::text", statusColumn);

        var alternateKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT string_agg(a.attname, ',' ORDER BY k.ord) AS "Value"
                FROM pg_constraint c
                CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
                WHERE c.conrelid = 'public.customer_contacts'::regclass
                  AND c.contype = 'u'
                  AND c.conname = 'AK_customer_contacts_customer_id_id'
                """)
            .SingleAsync();
        Assert.Equal("customer_id,id", alternateKey);

        var primaryIndexIsUnique = await context.Database
            .SqlQueryRaw<bool>("""
                SELECT i.indisunique AS "Value"
                FROM pg_index i
                JOIN pg_class c ON c.oid = i.indexrelid
                WHERE c.relname = 'ux_customer_contacts_primary'
                """)
            .SingleAsync();
        Assert.True(primaryIndexIsUnique);

        var primaryIndexPredicate = await context.Database
            .SqlQueryRaw<string>("""
                SELECT coalesce(pg_get_expr(i.indpred, i.indrelid), '') AS "Value"
                FROM pg_index i
                JOIN pg_class c ON c.oid = i.indexrelid
                WHERE c.relname = 'ux_customer_contacts_primary'
                """)
            .SingleAsync();
        var normalizedPredicate = primaryIndexPredicate.Replace("(", string.Empty).Replace(")", string.Empty).Trim();
        Assert.Equal("is_primary = true", normalizedPredicate);

        var foreignKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_customer_contacts_customers_customer_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("customers:r", foreignKey);
    }

    [PostgresFact]
    public async Task Customer_contacts_allow_only_one_primary_contact_per_customer()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-CT-PRIMARY");
        var customerA = await InsertCustomerAsync(context, branchId, "Primary A");
        var customerB = await InsertCustomerAsync(context, branchId, "Primary B");

        var primaryA = Guid.NewGuid();
        await InsertContactAsync(context, primaryA, customerA, "Primary A1", true);

        var duplicatePrimary = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertContactAsync(context, Guid.NewGuid(), customerA, "Primary A2", true));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicatePrimary.SqlState);
        Assert.Equal("ux_customer_contacts_primary", duplicatePrimary.ConstraintName);

        await InsertContactAsync(context, Guid.NewGuid(), customerB, "Primary B1", true);
        await InsertContactAsync(context, Guid.NewGuid(), customerA, "Secondary A1", false);
        await InsertContactAsync(context, Guid.NewGuid(), customerA, "Secondary A2", false);

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE customer_contacts SET is_primary = false WHERE id = {primaryA}");

        await InsertContactAsync(context, Guid.NewGuid(), customerA, "Primary A3", true);

        var primaryCount = await context.Database
            .SqlQuery<int>(
                $"""
                SELECT count(*)::int AS "Value"
                FROM customer_contacts
                WHERE customer_id = {customerA} AND is_primary = true
                """)
            .SingleAsync();
        Assert.Equal(1, primaryCount);
    }

    [PostgresFact]
    public async Task Customer_contacts_primary_uniqueness_does_not_depend_on_status()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var predicate = await context.Database
            .SqlQueryRaw<string>("""
                SELECT coalesce(pg_get_expr(i.indpred, i.indrelid), '') AS "Value"
                FROM pg_index i
                JOIN pg_class c ON c.oid = i.indexrelid
                WHERE c.relname = 'ux_customer_contacts_primary'
                """)
            .SingleAsync();
        Assert.DoesNotContain("status", predicate, StringComparison.OrdinalIgnoreCase);

        var branchId = await InsertBranchAsync(context, "S21-CT-STATUS");
        var customerId = await InsertCustomerAsync(context, branchId, "Status Customer");

        await InsertContactAsync(context, Guid.NewGuid(), customerId, "Active Primary", true, "ACTIVE");

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertContactAsync(context, Guid.NewGuid(), customerId, "Inactive Primary", true, "INACTIVE"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("ux_customer_contacts_primary", exception.ConstraintName);
    }

    [PostgresFact]
    public async Task Customer_contacts_status_defaults_to_ACTIVE_and_is_not_null()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-CT-STATUSDEF");
        var customerId = await InsertCustomerAsync(context, branchId, "Default Status Customer");

        var defaultedId = Guid.NewGuid();
        await InsertContactAsync(context, defaultedId, customerId, "Default Status", false);

        var defaultedStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customer_contacts WHERE id = {defaultedId}")
            .SingleAsync();
        Assert.Equal("ACTIVE", defaultedStatus);

        var inactiveId = Guid.NewGuid();
        await InsertContactAsync(context, inactiveId, customerId, "Inactive Status", false, "INACTIVE");

        var inactiveStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customer_contacts WHERE id = {inactiveId}")
            .SingleAsync();
        Assert.Equal("INACTIVE", inactiveStatus);

        var nullException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, status, created_at)
                VALUES ({Guid.NewGuid()}, {customerId}, 'Null Status', 'ns@test', '+1', 'Head', false, NULL, now())
                """));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, nullException.SqlState);
    }

    [PostgresFact]
    public async Task Customer_contacts_require_existing_customer_and_restrict_customer_delete()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var missingCustomerException = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertContactAsync(context, Guid.NewGuid(), Guid.NewGuid(), "Orphan Contact", false));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missingCustomerException.SqlState);

        var branchId = await InsertBranchAsync(context, "S21-CT-FK");
        var customerId = await InsertCustomerAsync(context, branchId, "FK Customer");
        await InsertContactAsync(context, Guid.NewGuid(), customerId, "Linked Contact", true);

        var deleteException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM customers WHERE id = {customerId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteException.SqlState);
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

    private static async Task<Guid> InsertCustomerAsync(
        ServiceFlowDbContext context,
        Guid branchId,
        string name)
    {
        var customerId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerId}, {branchId}, {name}, 'Owner', '+1', 'customer@test', 'Address', 'ACTIVE', now(), now())
            """);
        return customerId;
    }

    private static Task<int> InsertContactAsync(
        ServiceFlowDbContext context,
        Guid contactId,
        Guid customerId,
        string fullName,
        bool isPrimary,
        string? status = null)
    {
        if (status is null)
        {
            return context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, created_at)
                VALUES ({contactId}, {customerId}, {fullName}, 'contact@test', '+1', 'Head', {isPrimary}, now())
                """);
        }

        return context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, status, created_at)
            VALUES ({contactId}, {customerId}, {fullName}, 'contact@test', '+1', 'Head', {isPrimary}, {status}, now())
            """);
    }
}
