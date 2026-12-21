using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class CustomerContactSchemaTests
{
    [PostgresFact]
    public async Task Physical_contact_schema_and_constraints_exist()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var table = await context.Database
            .SqlQueryRaw<string>("SELECT to_regclass('public.customer_contacts')::text AS \"Value\"")
            .SingleAsync();
        Assert.Equal("customer_contacts", table);

        var uniqueContact = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM pg_indexes
                WHERE schemaname = 'public'
                  AND indexname = 'ux_customer_user_accounts_contact_id'
                  AND indexdef LIKE '%UNIQUE%'
                """)
            .SingleAsync();
        Assert.Equal(1, uniqueContact);

        var contactAlternateKey = await context.Database
            .SqlQueryRaw<int>(
                """
                SELECT count(*)::int AS "Value"
                FROM pg_constraint
                WHERE conname = 'AK_customer_contacts_customer_id_id'
                  AND contype = 'u'
                """)
            .SingleAsync();
        Assert.Equal(1, contactAlternateKey);

        var compositeForeignKey = await context.Database
            .SqlQueryRaw<string>(
                """
                SELECT confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname LIKE 'FK_customer_user_accounts_customer_contacts%'
                  AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("r", compositeForeignKey);
    }

    [PostgresFact]
    public async Task Contact_of_another_customer_is_rejected_by_composite_foreign_key()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "74");
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
                VALUES ({fixture.CustomerB}, {fixture.UserA}, {fixture.ContactA}, now())
                """));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [PostgresFact]
    public async Task Null_contact_id_binds_the_account_to_the_whole_customer()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var fixture = await CreateFixtureAsync(context, "79");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at)
            VALUES ({fixture.CustomerA}, {fixture.UserA}, NULL, now())
            """);

        var stored = await context.Database
            .SqlQuery<int>(
                $"""
                SELECT count(*)::int AS "Value"
                FROM customer_user_accounts
                WHERE customer_id = {fixture.CustomerA}
                  AND user_id = {fixture.UserA}
                  AND contact_id IS NULL
                """)
            .SingleAsync();
        Assert.Equal(1, stored);
    }

    private static async Task<Fixture> CreateFixtureAsync(
        ServiceFlowDbContext context,
        string suffix)
    {
        var branchId = Guid.NewGuid();
        var customerA = Guid.NewGuid();
        var customerB = Guid.NewGuid();
        var contactA = Guid.NewGuid();
        var contactB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var branchCode = "B-" + suffix;
        var branchName = "Branch " + suffix;
        var customerAName = "Customer A " + suffix;
        var customerBName = "Customer B " + suffix;
        var customerAEmail = "a-" + suffix + "@test";
        var customerBEmail = "b-" + suffix + "@test";
        var userAEmail = "ua-" + suffix + "@test";
        var userBEmail = "ub-" + suffix + "@test";
        var userAUserName = "ua-" + suffix;
        var userBUserName = "ub-" + suffix;

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({branchId}, {branchCode}, {branchName}, 'UTC', true, now());

            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerA}, {branchId}, {customerAName}, 'A', '+1', {customerAEmail}, 'A', 'ACTIVE', now(), now()),
                   ({customerB}, {branchId}, {customerBName}, 'B', '+2', {customerBEmail}, 'B', 'ACTIVE', now(), now());

            INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, created_at)
            VALUES ({contactA}, {customerA}, 'Contact A', 'ca@test', '+1', 'Head', true, now()),
                   ({contactB}, {customerB}, 'Contact B', 'cb@test', '+2', 'Head', true, now());

            INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed,
                               phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count,
                               full_name, status, created_at, updated_at)
            VALUES ({userA}, {userAEmail}, {userAEmail.ToUpperInvariant()}, {userAUserName}, {userAUserName.ToUpperInvariant()}, false,
                    false, false, true, 0, 'User A', 'ACTIVE', now(), now()),
                   ({userB}, {userBEmail}, {userBEmail.ToUpperInvariant()}, {userBUserName}, {userBUserName.ToUpperInvariant()}, false,
                    false, false, true, 0, 'User B', 'ACTIVE', now(), now());
            """);

        return new Fixture(customerA, customerB, contactA, contactB, userA, userB);
    }

    private sealed record Fixture(
        Guid CustomerA,
        Guid CustomerB,
        Guid ContactA,
        Guid ContactB,
        Guid UserA,
        Guid UserB);
}
