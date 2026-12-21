using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class CustomerMigrationUpgradeTests
{
    private const string R42Migration = "20261215090000_AddCustomerBranchImmutability";
    private const string S21Migration = "20261215120000_S21CustomerContactAccountPersistence";

    [PostgresFact]
    public async Task Upgrade_from_r42_preserves_data_and_applies_S2_1_constraints()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(R42Migration);

        var branchId = Guid.NewGuid();
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        var customerActive = Guid.NewGuid();
        var customerInactive = Guid.NewGuid();
        var contactActive = Guid.NewGuid();
        var contactInactive = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({branchId}, 'S21-UPG', 'Upgrade Branch', 'UTC', true, now());

            INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed,
                               phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count,
                               full_name, status, created_at, updated_at)
            VALUES ({user1}, 'upg-u1@test', 'UPG-U1@TEST', 'upg-u1', 'UPG-U1', false, false, false, true, 0, 'Upgrade User 1', 'ACTIVE', now(), now()),
                   ({user2}, 'upg-u2@test', 'UPG-U2@TEST', 'upg-u2', 'UPG-U2', false, false, false, true, 0, 'Upgrade User 2', 'ACTIVE', now(), now());

            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerActive}, {branchId}, 'Legacy Active', 'Owner A', '+1', 'legacy-a@test', 'Address A', 'Active', now(), now()),
                   ({customerInactive}, {branchId}, 'Legacy Inactive', 'Owner I', '+2', 'legacy-i@test', 'Address I', 'Inactive', now(), now());

            INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, created_at)
            VALUES ({contactActive}, {customerActive}, 'Legacy Contact', 'lc@test', '+1', 'Head', true, now()),
                   ({contactInactive}, {customerInactive}, 'Legacy Inactive Contact', 'lci@test', '+2', 'Staff', false, now());

            INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
            VALUES ({customerActive}, {user1}, {contactActive}, now());
            """);

        await migrator.MigrateAsync(S21Migration);

        var activeState = await context.Database
            .SqlQuery<string>(
                $"""
                SELECT status || ':' || kind || ':' || name AS "Value"
                FROM customers WHERE id = {customerActive}
                """)
            .SingleAsync();
        Assert.Equal("ACTIVE:company:Legacy Active", activeState);

        var inactiveState = await context.Database
            .SqlQuery<string>(
                $"""
                SELECT status || ':' || kind || ':' || name AS "Value"
                FROM customers WHERE id = {customerInactive}
                """)
            .SingleAsync();
        Assert.Equal("INACTIVE:company:Legacy Inactive", inactiveState);

        var contactStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customer_contacts WHERE id = {contactActive}")
            .SingleAsync();
        Assert.Equal("ACTIVE", contactStatus);

        var accountStatus = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customer_user_accounts WHERE user_id = {user1}")
            .SingleAsync();
        Assert.Equal("ACTIVE", accountStatus);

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

        var branchFkException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                VALUES ({Guid.NewGuid()}, {Guid.NewGuid()}, 'Missing Branch', 'A', '+1', 'mb@test', 'A', 'ACTIVE', now(), now())
                """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, branchFkException.SqlState);

        var duplicatePrimaryException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, created_at)
                VALUES ({Guid.NewGuid()}, {customerActive}, 'Second Primary', 'sp@test', '+1', 'Head', true, now())
                """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicatePrimaryException.SqlState);
        Assert.Equal("ux_customer_contacts_primary", duplicatePrimaryException.ConstraintName);

        var secondBindingException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
                VALUES ({customerInactive}, {user1}, NULL, now())
                """));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, secondBindingException.SqlState);

        var foreignContactException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
                VALUES ({customerActive}, {user2}, {contactInactive}, now())
                """));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreignContactException.SqlState);

        // The current EF model includes columns added after S2.1 (attachments, anonymization);
        // upgrade to the latest migration before reading typed entities.
        await migrator.MigrateAsync();

        await using (var ef = database.CreateContext())
        {
            var active = await ef.Customers.AsNoTracking().SingleAsync(item => item.Id == customerActive);
            Assert.Equal(CustomerStatus.Active, active.Status);
            Assert.Equal(CustomerKind.Company, active.Kind);
            Assert.Equal("Legacy Active", active.Name);
            Assert.Null(active.ArchivedAt);
            Assert.Null(active.ArchivedBy);
            Assert.Null(active.ArchiveReason);

            var inactive = await ef.Customers.AsNoTracking().SingleAsync(item => item.Id == customerInactive);
            Assert.Equal(CustomerStatus.Inactive, inactive.Status);
            Assert.Equal(CustomerKind.Company, inactive.Kind);

            var contact = await ef.CustomerContacts.AsNoTracking().SingleAsync(item => item.Id == contactActive);
            Assert.Equal("ACTIVE", contact.Status);
            Assert.True(contact.IsPrimary);

            var account = await ef.CustomerUserAccounts.AsNoTracking().SingleAsync(item => item.UserId == user1);
            Assert.Equal(customerActive, account.CustomerId);
            Assert.Equal(contactActive, account.ContactId);
            Assert.Equal("ACTIVE", account.Status);
        }

        await migrator.MigrateAsync(R42Migration);

        var appliedAfterDown = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(9, appliedAfterDown.Length);
        Assert.Equal(R42Migration, appliedAfterDown[^1]);
        Assert.DoesNotContain(S21Migration, appliedAfterDown);

        var removedColumns = await context.Database
            .SqlQueryRaw<int>("""
                SELECT (
                    (SELECT count(*)::int FROM information_schema.columns
                     WHERE table_schema = 'public' AND table_name = 'customers'
                       AND column_name IN ('kind', 'archived_at', 'archived_by', 'archive_reason'))
                    + (SELECT count(*)::int FROM information_schema.columns
                       WHERE table_schema = 'public' AND table_name = 'customer_contacts' AND column_name = 'status')
                    + (SELECT count(*)::int FROM information_schema.columns
                       WHERE table_schema = 'public' AND table_name = 'customer_user_accounts' AND column_name = 'status')
                ) AS "Value"
                """)
            .SingleAsync();
        Assert.Equal(0, removedColumns);

        var restoredPrimaryKey = await context.Database
            .SqlQueryRaw<string>("""
                SELECT string_agg(a.attname, ',' ORDER BY k.ord) AS "Value"
                FROM pg_constraint c
                CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
                WHERE c.conrelid = 'public.customer_user_accounts'::regclass AND c.contype = 'p'
                """)
            .SingleAsync();
        Assert.Equal("customer_id,user_id", restoredPrimaryKey);

        var activeStatusAfterDown = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customers WHERE id = {customerActive}")
            .SingleAsync();
        Assert.Equal("Active", activeStatusAfterDown);

        var inactiveStatusAfterDown = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customers WHERE id = {customerInactive}")
            .SingleAsync();
        Assert.Equal("Inactive", inactiveStatusAfterDown);

        var preserved = await context.Database
            .SqlQueryRaw<int>("""
                SELECT (
                    (SELECT count(*)::int FROM customers)
                    + (SELECT count(*)::int FROM customer_contacts)
                    + (SELECT count(*)::int FROM customer_user_accounts)
                ) AS "Value"
                """)
            .SingleAsync();
        Assert.Equal(5, preserved);

        var restoredIndexes = await context.Database
            .SqlQueryRaw<string>("""
                SELECT
                    (SELECT count(*)::int FROM pg_indexes
                     WHERE schemaname = 'public' AND indexname = 'ux_customer_contacts_primary')::text
                    || ':' ||
                    (SELECT count(*)::int FROM pg_indexes
                     WHERE schemaname = 'public' AND indexname = 'IX_customer_user_accounts_user_id')::text
                    AS "Value"
                """)
            .SingleAsync();
        Assert.Equal("0:1", restoredIndexes);
    }

    [PostgresFact]
    public async Task Upgrade_rejects_unknown_customer_status_without_partial_apply()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var migrator = context.Database.GetService<IMigrator>();

        await migrator.MigrateAsync(R42Migration);

        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({branchId}, 'S21-BADSTATUS', 'Bad Status Branch', 'UTC', true, now());

            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerId}, {branchId}, 'Archived Legacy', 'Owner', '+1', 'archived@test', 'Address', 'Archived', now(), now());
            """);

        var exception = await Record.ExceptionAsync(() => migrator.MigrateAsync(S21Migration));

        Assert.NotNull(exception);
        var postgresException = FindPostgresException(exception);
        Assert.NotNull(postgresException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresException!.SqlState);

        await using var verification = database.CreateContext();

        var applied = (await verification.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(9, applied.Length);
        Assert.Equal(R42Migration, applied[^1]);
        Assert.DoesNotContain(S21Migration, applied);

        var addedColumns = await verification.Database
            .SqlQueryRaw<int>("""
                SELECT (
                    (SELECT count(*)::int FROM information_schema.columns
                     WHERE table_schema = 'public' AND table_name = 'customers'
                       AND column_name IN ('kind', 'archived_at', 'archived_by', 'archive_reason'))
                    + (SELECT count(*)::int FROM information_schema.columns
                       WHERE table_schema = 'public' AND table_name = 'customer_contacts' AND column_name = 'status')
                    + (SELECT count(*)::int FROM information_schema.columns
                       WHERE table_schema = 'public' AND table_name = 'customer_user_accounts' AND column_name = 'status')
                ) AS "Value"
                """)
            .SingleAsync();
        Assert.Equal(0, addedColumns);

        var storedStatus = await verification.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customers WHERE id = {customerId}")
            .SingleAsync();
        Assert.Equal("Archived", storedStatus);

        var customerCount = await verification.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM customers")
            .SingleAsync();
        Assert.Equal(1, customerCount);

        var primaryKey = await verification.Database
            .SqlQueryRaw<string>("""
                SELECT string_agg(a.attname, ',' ORDER BY k.ord) AS "Value"
                FROM pg_constraint c
                CROSS JOIN LATERAL unnest(c.conkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
                WHERE c.conrelid = 'public.customer_user_accounts'::regclass AND c.contype = 'p'
                """)
            .SingleAsync();
        Assert.Equal("customer_id,user_id", primaryKey);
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
