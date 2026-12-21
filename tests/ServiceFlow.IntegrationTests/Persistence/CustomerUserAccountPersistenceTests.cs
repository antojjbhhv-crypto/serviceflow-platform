using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class CustomerUserAccountPersistenceTests
{
    [PostgresFact]
    public async Task Customer_user_accounts_schema_has_user_id_pk_unique_and_composite_fk()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var columns = await context.Database
            .SqlQueryRaw<string>("""
                SELECT column_name AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customer_user_accounts'
                """)
            .ToListAsync();
        Assert.Contains("status", columns);

        var statusColumn = await context.Database
            .SqlQueryRaw<string>("""
                SELECT is_nullable || ':' || coalesce(column_default, '') AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customer_user_accounts' AND column_name = 'status'
                """)
            .SingleAsync();
        Assert.Equal("NO:'ACTIVE'::text", statusColumn);

        var primaryKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT string_agg(a.attname, ',' ORDER BY k.ord) AS "Value"
                FROM pg_constraint c
                CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
                WHERE c.conrelid = 'public.customer_user_accounts'::regclass AND c.contype = 'p'
                """)
            .SingleAsync();
        Assert.Equal("user_id", primaryKey);

        var customerUserUnique = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname = 'IX_customer_user_accounts_customer_id_user_id'
                  AND indexdef LIKE 'CREATE UNIQUE INDEX%'
                  AND indexdef LIKE '%(customer_id, user_id)%'
                """)
            .SingleAsync();
        Assert.Equal(1, customerUserUnique);

        var contactUnique = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname = 'ux_customer_user_accounts_contact_id'
                  AND indexdef LIKE 'CREATE UNIQUE INDEX%'
                """)
            .SingleAsync();
        Assert.Equal(1, contactUnique);

        var compositeForeignKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname LIKE 'FK_customer_user_accounts_customer_contacts%' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("customer_contacts:r", compositeForeignKey);

        var customerForeignKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_customer_user_accounts_customers_customer_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("customers:r", customerForeignKey);

        var userForeignKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_customer_user_accounts_users_user_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("users:r", userForeignKey);

        var legacyUserIndex = await context.Database
            .SqlQueryRaw<int>("""
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public' AND indexname = 'IX_customer_user_accounts_user_id'
                """)
            .SingleAsync();
        Assert.Equal(0, legacyUserIndex);
    }

    [PostgresFact]
    public async Task Customer_user_accounts_allow_one_binding_per_user()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "T15");

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, null);

        var secondCustomerException = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAccountAsync(context, fixture.CustomerB, fixture.UserA, null));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, secondCustomerException.SqlState);
        Assert.Equal("PK_customer_user_accounts", secondCustomerException.ConstraintName);

        var duplicateException = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, null));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateException.SqlState);

        var userOfCustomerA = await context.Database
            .SqlQuery<int>(
                $"""
                SELECT count(*)::int AS "Value"
                FROM customer_user_accounts
                WHERE customer_id = {fixture.CustomerA} AND user_id = {fixture.UserB}
                """)
            .SingleAsync();
        Assert.Equal(0, userOfCustomerA);

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserB, null);
        await InsertAccountAsync(context, fixture.CustomerB, fixture.UserC, null);

        var total = await context.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM customer_user_accounts")
            .SingleAsync();
        Assert.Equal(3, total);
    }

    [PostgresFact]
    public async Task Customer_user_accounts_contact_must_belong_to_same_customer_and_be_unique()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "T16");

        var foreignContactException = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, fixture.ContactB));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreignContactException.SqlState);

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, fixture.ContactA);

        var duplicateContactException = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertAccountAsync(context, fixture.CustomerA, fixture.UserB, fixture.ContactA));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicateContactException.SqlState);
        Assert.Equal("ux_customer_user_accounts_contact_id", duplicateContactException.ConstraintName);

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserB, null);
        await InsertAccountAsync(context, fixture.CustomerB, fixture.UserC, null);

        var nullContactCount = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM customer_user_accounts
                WHERE contact_id IS NULL
                """)
            .SingleAsync();
        Assert.Equal(2, nullContactCount);
    }

    [PostgresFact]
    public async Task Customer_user_accounts_status_defaults_to_ACTIVE_and_is_not_null()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "T17");

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, null);

        var defaultedStatus = await context.Database
            .SqlQuery<string>(
                $"""
                SELECT status AS "Value"
                FROM customer_user_accounts
                WHERE user_id = {fixture.UserA}
                """)
            .SingleAsync();
        Assert.Equal("ACTIVE", defaultedStatus);

        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserB, null, "INACTIVE");

        var inactiveStatus = await context.Database
            .SqlQuery<string>(
                $"""
                SELECT status AS "Value"
                FROM customer_user_accounts
                WHERE user_id = {fixture.UserB}
                """)
            .SingleAsync();
        Assert.Equal("INACTIVE", inactiveStatus);

        var nullException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, status, created_at)
                VALUES ({fixture.CustomerA}, {fixture.UserC}, NULL, NULL, now())
                """));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, nullException.SqlState);
    }

    [PostgresFact]
    public async Task Customer_user_accounts_delete_rules_are_restrict()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "T18");
        await InsertAccountAsync(context, fixture.CustomerA, fixture.UserA, fixture.ContactA);

        var deleteCustomer = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM customers WHERE id = {fixture.CustomerA}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteCustomer.SqlState);

        var deleteUser = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM users WHERE id = {fixture.UserA}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteUser.SqlState);

        var deleteContact = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM customer_contacts WHERE id = {fixture.ContactA}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteContact.SqlState);

        var remaining = await context.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM customer_user_accounts")
            .SingleAsync();
        Assert.Equal(1, remaining);
    }

    private static async Task<Fixture> CreateFixtureAsync(ServiceFlowDbContext context, string suffix)
    {
        var branchId = Guid.NewGuid();
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var contactA = Guid.NewGuid();
        var contactB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var userC = Guid.NewGuid();

        var branchCode = "S21-UA-" + suffix;
        var branchName = "Branch " + suffix;
        var customerAName = "Customer A " + suffix;
        var customerBName = "Customer B " + suffix;
        var customerAEmail = "a-" + suffix + "@test";
        var customerBEmail = "b-" + suffix + "@test";
        var contactAName = "Contact A " + suffix;
        var contactBName = "Contact B " + suffix;
        var userAEmail = "ua-" + suffix + "@test";
        var userBEmail = "ub-" + suffix + "@test";
        var userCEmail = "uc-" + suffix + "@test";
        var userAUserName = "ua-" + suffix;
        var userBUserName = "ub-" + suffix;
        var userCUserName = "uc-" + suffix;

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({branchId}, {branchCode}, {branchName}, 'UTC', true, now());

            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerA}, {branchId}, {customerAName}, 'A', '+1', {customerAEmail}, 'A', 'ACTIVE', now(), now()),
                   ({customerB}, {branchId}, {customerBName}, 'B', '+2', {customerBEmail}, 'B', 'ACTIVE', now(), now());

            INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, created_at)
            VALUES ({contactA}, {customerA}, {contactAName}, 'ca@test', '+1', 'Head', true, now()),
                   ({contactB}, {customerB}, {contactBName}, 'cb@test', '+2', 'Head', true, now());

            INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed,
                               phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count,
                               full_name, status, created_at, updated_at)
            VALUES ({userA}, {userAEmail}, {userAEmail.ToUpperInvariant()}, {userAUserName}, {userAUserName.ToUpperInvariant()}, false, false, false, true, 0, 'User A', 'ACTIVE', now(), now()),
                   ({userB}, {userBEmail}, {userBEmail.ToUpperInvariant()}, {userBUserName}, {userBUserName.ToUpperInvariant()}, false, false, false, true, 0, 'User B', 'ACTIVE', now(), now()),
                   ({userC}, {userCEmail}, {userCEmail.ToUpperInvariant()}, {userCUserName}, {userCUserName.ToUpperInvariant()}, false, false, false, true, 0, 'User C', 'ACTIVE', now(), now());
            """);

        return new Fixture(branchId, customerA, customerB, contactA, contactB, userA, userB, userC);
    }

    private static Task<int> InsertAccountAsync(
        ServiceFlowDbContext context,
        Guid customerId,
        Guid userId,
        Guid? contactId,
        string? status = null)
    {
        if (contactId is null && status is null)
        {
            return context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
                VALUES ({customerId}, {userId}, NULL, now())
                """);
        }

        if (contactId is null)
        {
            return context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, status, created_at)
                VALUES ({customerId}, {userId}, NULL, {status}, now())
                """);
        }

        if (status is null)
        {
            return context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
                VALUES ({customerId}, {userId}, {contactId.Value}, now())
                """);
        }

        return context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, status, created_at)
            VALUES ({customerId}, {userId}, {contactId.Value}, {status}, now())
            """);
    }

    private sealed record Fixture(
        Guid BranchId,
        Guid CustomerA,
        Guid CustomerB,
        Guid ContactA,
        Guid ContactB,
        Guid UserA,
        Guid UserB,
        Guid UserC);
}
