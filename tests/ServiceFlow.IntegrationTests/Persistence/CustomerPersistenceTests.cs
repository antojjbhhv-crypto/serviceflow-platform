using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence;
using Xunit.Abstractions;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class CustomerPersistenceTests
{
    private readonly ITestOutputHelper _output;

    public CustomerPersistenceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [PostgresFact]
    public async Task Customers_schema_has_ER_columns_fk_and_checks()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var columns = await context.Database
            .SqlQueryRaw<string>("""
                SELECT column_name AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customers'
                """)
            .ToListAsync();

        Assert.Contains("kind", columns);
        Assert.Contains("archived_at", columns);
        Assert.Contains("archived_by", columns);
        Assert.Contains("archive_reason", columns);

        var kindColumn = await context.Database
            .SqlQueryRaw<string>("""
                SELECT is_nullable || ':' || coalesce(column_default, '') AS "Value"
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'customers' AND column_name = 'kind'
                """)
            .SingleAsync();
        Assert.Equal("NO:'company'::text", kindColumn);

        var branchFk = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_customers_branches_branch_id' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("branches:r", branchFk);

        var archivedByFk = await context.Database
            .SqlQueryRaw<string>("""
                SELECT confrelid::regclass::text || ':' || confdeltype::text AS "Value"
                FROM pg_constraint
                WHERE conname = 'FK_customers_users_archived_by' AND contype = 'f'
                """)
            .SingleAsync();
        Assert.Equal("users:r", archivedByFk);

        var checkNames = await context.Database
            .SqlQueryRaw<string>("""
                SELECT conname AS "Value"
                FROM pg_constraint
                WHERE conrelid = 'public.customers'::regclass AND contype = 'c'
                """)
            .ToListAsync();

        Assert.Contains("ck_customers_kind", checkNames);
        Assert.Contains("ck_customers_status", checkNames);
        Assert.Contains("ck_customers_name_not_empty", checkNames);
    }

    [PostgresFact]
    public async Task Customer_requires_existing_branch_and_referenced_branch_delete_is_restricted()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var missingBranchId = Guid.NewGuid();
        var customerWithMissingBranch = Guid.NewGuid();

        var insertException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                VALUES ({customerWithMissingBranch}, {missingBranchId}, 'No Branch', 'A', '+1', 'nb@test', 'A', 'ACTIVE', now(), now())
                """));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, insertException.SqlState);

        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({branchId}, 'S21-C-BRANCH', 'S21 Branch', 'UTC', true, now());

            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerId}, {branchId}, 'With Branch', 'A', '+1', 'wb@test', 'A', 'ACTIVE', now(), now());
            """);

        var deleteException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM branches WHERE id = {branchId}"));

        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteException.SqlState);
    }

    [PostgresFact]
    public async Task Customer_kind_defaults_to_company_and_rejects_other_values()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-C-KIND");
        var defaultedId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var companyId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({defaultedId}, {branchId}, 'Default Kind', 'A', '+1', 'dk@test', 'A', 'ACTIVE', now(), now());
            """);

        var defaultedKind = await context.Database
            .SqlQuery<string>($"SELECT kind AS \"Value\" FROM customers WHERE id = {defaultedId}")
            .SingleAsync();
        Assert.Equal("company", defaultedKind);

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, kind, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({personId}, {branchId}, 'Person', 'person', 'A', '+1', 'p@test', 'A', 'ACTIVE', now(), now()),
                   ({companyId}, {branchId}, 'Company', 'company', 'A', '+1', 'c@test', 'A', 'ACTIVE', now(), now());
            """);

        var invalidException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customers (id, branch_id, name, kind, contact_person, phone, email, address, status, created_at, updated_at)
                VALUES ({Guid.NewGuid()}, {branchId}, 'Other', 'other', 'A', '+1', 'o@test', 'A', 'ACTIVE', now(), now())
                """));

        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidException.SqlState);
    }

    [PostgresFact]
    public async Task Customer_name_must_not_be_blank()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-C-NAME");
        var lcCtype = await context.Database
            .SqlQueryRaw<string>("""
                SELECT CASE
                         WHEN datlocprovider IN ('b', 'i') AND coalesce(datlocale, '') <> '' THEN datlocale
                         ELSE coalesce(nullif(datctype, ''), nullif(datlocale, ''), current_setting('lc_ctype', true), 'unknown')
                       END AS "Value"
                FROM pg_database
                WHERE datname = current_database()
                """)
            .SingleAsync();
        Assert.False(string.IsNullOrWhiteSpace(lcCtype), "PostgreSQL lc_ctype must be available for the whitespace assertion.");
        _output.WriteLine($"PostgreSQL lc_ctype: {lcCtype}");
        var localeProvider = await context.Database
            .SqlQueryRaw<string>("""
                SELECT datlocprovider::text || ':' || coalesce(datlocale, '') AS "Value"
                FROM pg_database
                WHERE datname = current_database()
                """)
            .SingleAsync();
        _output.WriteLine($"PostgreSQL locale provider: {localeProvider}");
        var serverEncoding = await context.Database
            .SqlQueryRaw<string>("SELECT current_setting('server_encoding') AS \"Value\"")
            .SingleAsync();
        _output.WriteLine($"PostgreSQL server_encoding: {serverEncoding}");
        Assert.Equal("UTF8", serverEncoding);

        var whitespaceCodePoints = new (string CodePoint, string Value)[]
        {
            ("U+0009 CHARACTER TABULATION", "\u0009"),
            ("U+000A LINE FEED", "\u000A"),
            ("U+000B LINE TABULATION", "\u000B"),
            ("U+000C FORM FEED", "\u000C"),
            ("U+000D CARRIAGE RETURN", "\u000D"),
            ("U+0020 SPACE", "\u0020"),
            ("U+0085 NEXT LINE", "\u0085"),
            ("U+00A0 NO-BREAK SPACE", "\u00A0"),
            ("U+1680 OGHAM SPACE MARK", "\u1680"),
            ("U+2000 EN QUAD", "\u2000"),
            ("U+2001 EM QUAD", "\u2001"),
            ("U+2002 EN SPACE", "\u2002"),
            ("U+2003 EM SPACE", "\u2003"),
            ("U+2004 THREE-PER-EM SPACE", "\u2004"),
            ("U+2005 FOUR-PER-EM SPACE", "\u2005"),
            ("U+2006 SIX-PER-EM SPACE", "\u2006"),
            ("U+2007 FIGURE SPACE", "\u2007"),
            ("U+2008 PUNCTUATION SPACE", "\u2008"),
            ("U+2009 THIN SPACE", "\u2009"),
            ("U+200A HAIR SPACE", "\u200A"),
            ("U+2028 LINE SEPARATOR", "\u2028"),
            ("U+2029 PARAGRAPH SEPARATOR", "\u2029"),
            ("U+202F NARROW NO-BREAK SPACE", "\u202F"),
            ("U+205F MEDIUM MATHEMATICAL SPACE", "\u205F"),
            ("U+3000 IDEOGRAPHIC SPACE", "\u3000")
        };

        var whitespaceOnlyNames = whitespaceCodePoints
            .Concat(new (string CodePoint, string Value)[]
            {
                ("U+0020 SPACE (three characters)", "   "),
                ("U+0020/U+0009/U+000A mixed whitespace", " \t\n"),
                ("U+000D/U+000A CRLF", "\r\n"),
                ("all 25 Unicode whitespace characters", string.Concat(whitespaceCodePoints.Select(item => item.Value)))
            });

        foreach (var (codePoint, blank) in whitespaceOnlyNames)
        {
            var email = $"{Guid.NewGuid():N}@blank.test";
            var exception = await Record.ExceptionAsync(() =>
                context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                    VALUES ({Guid.NewGuid()}, {branchId}, {blank}, 'A', '+1', {email}, 'A', 'ACTIVE', now(), now())
                    """));

            Assert.True(
                exception is PostgresException postgresException &&
                postgresException.SqlState == PostgresErrorCodes.CheckViolation,
                $"Expected ck_customers_name_not_empty to reject {codePoint}; PostgreSQL lc_ctype='{lcCtype}'. " +
                $"Actual exception: {exception?.GetType().FullName ?? "none"}. {exception?.Message}");
        }

        var validId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({validId}, {branchId}, '  Valid Name  ', 'A', '+1', 'valid@test', 'A', 'ACTIVE', now(), now());
            """);

        var storedName = await context.Database
            .SqlQuery<string>($"SELECT name AS \"Value\" FROM customers WHERE id = {validId}")
            .SingleAsync();
        Assert.Equal("  Valid Name  ", storedName);
    }

    [PostgresFact]
    public async Task Customer_status_rejects_values_outside_G15_codes()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-C-STATUS");

        foreach (var invalid in new[] { "Active", "inactive" })
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                    VALUES ({Guid.NewGuid()}, {branchId}, 'Invalid Status', 'A', '+1', 'is@test', 'A', {invalid}, now(), now())
                    """));

            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        }

        var nullException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                VALUES ({Guid.NewGuid()}, {branchId}, 'Null Status', 'A', '+1', 'ns@test', 'A', NULL, now(), now())
                """));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, nullException.SqlState);

        var activeId = Guid.NewGuid();
        var inactiveId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({activeId}, {branchId}, 'Active', 'A', '+1', 'a@test', 'A', 'ACTIVE', now(), now()),
                   ({inactiveId}, {branchId}, 'Inactive', 'A', '+1', 'i@test', 'A', 'INACTIVE', now(), now());
            """);

        var statuses = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customers WHERE id IN ({activeId}, {inactiveId}) ORDER BY status")
            .ToListAsync();
        Assert.Equal(new[] { "ACTIVE", "INACTIVE" }, statuses);
    }

    [PostgresFact]
    public async Task Customer_EF_roundtrip_stores_ACTIVE_and_maps_new_properties()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = Guid.NewGuid();
        context.Branches.Add(new Branch
        {
            Id = branchId,
            Code = "S21-C-EF",
            Name = "EF Branch",
            DisplayTimezone = "UTC",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        });

        var customer = Customer.Create(branchId, "EF Customer", "Owner", "+1", "efc@test", "Address");
        context.Customers.Add(customer);
        await context.SaveChangesAsync();

        var stored = await context.Database
            .SqlQuery<string>($"SELECT status || ':' || kind AS \"Value\" FROM customers WHERE id = {customer.Id}")
            .SingleAsync();
        Assert.Equal("ACTIVE:company", stored);

        await using (var read = database.CreateContext())
        {
            var loaded = await read.Customers.SingleAsync(item => item.Id == customer.Id);
            Assert.Equal(CustomerStatus.Active, loaded.Status);
            Assert.Equal(CustomerKind.Company, loaded.Kind);
            Assert.Null(loaded.ArchivedAt);
            Assert.Null(loaded.ArchivedBy);
            Assert.Null(loaded.ArchiveReason);

            loaded.Deactivate();
            await read.SaveChangesAsync();
        }

        var deactivated = await context.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM customers WHERE id = {customer.Id}")
            .SingleAsync();
        Assert.Equal("INACTIVE", deactivated);

        await using var finalRead = database.CreateContext();
        var reloaded = await finalRead.Customers.SingleAsync(item => item.Id == customer.Id);
        Assert.Equal(CustomerStatus.Inactive, reloaded.Status);
        Assert.Equal(CustomerKind.Company, reloaded.Kind);
    }

    [PostgresFact]
    public async Task Customer_archive_fields_roundtrip_and_archived_by_fk_restricts_user_delete()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-C-ARCHIVE");
        var userId = await InsertUserAsync(context, "s21-archive");
        var customerId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerId}, {branchId}, 'Archive Customer', 'A', '+1', 'arch@test', 'A', 'INACTIVE', now(), now());
            """);

        var archivedAt = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        const string archiveReason = "Customer requested archiving.";

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE customers
            SET archived_at = {archivedAt}, archived_by = {userId}, archive_reason = {archiveReason}
            WHERE id = {customerId}
            """);

        await using (var read = database.CreateContext())
        {
            var loaded = await read.Customers.SingleAsync(item => item.Id == customerId);
            Assert.Equal(archivedAt, loaded.ArchivedAt);
            Assert.Equal(userId, loaded.ArchivedBy);
            Assert.Equal(archiveReason, loaded.ArchiveReason);
        }

        var deleteException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM users WHERE id = {userId}"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleteException.SqlState);

        var unknownUserException = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE customers SET archived_by = {Guid.NewGuid()} WHERE id = {customerId}"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, unknownUserException.SqlState);
    }

    [PostgresFact]
    public async Task Customer_branch_id_update_is_rejected_by_immutability_trigger()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var branchId = await InsertBranchAsync(context, "S21-C-IMM1");
        var otherBranchId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
            VALUES ({otherBranchId}, 'S21-C-IMM2', 'Other Branch', 'UTC', true, now());
            """);

        var customerId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({customerId}, {branchId}, 'Immutable Branch', 'A', '+1', 'imm@test', 'A', 'ACTIVE', now(), now());
            """);

        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE customers SET branch_id = {otherBranchId} WHERE id = {customerId}"));
        Assert.Equal("55000", exception.SqlState);

        var storedBranchId = await context.Database
            .SqlQuery<Guid>($"SELECT branch_id AS \"Value\" FROM customers WHERE id = {customerId}")
            .SingleAsync();
        Assert.Equal(branchId, storedBranchId);

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE customers SET name = 'Renamed' WHERE id = {customerId}");

        var storedName = await context.Database
            .SqlQuery<string>($"SELECT name AS \"Value\" FROM customers WHERE id = {customerId}")
            .SingleAsync();
        Assert.Equal("Renamed", storedName);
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
        var userName = suffix;
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed,
                               phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count,
                               full_name, status, created_at, updated_at)
            VALUES ({userId}, {email}, {email.ToUpperInvariant()}, {userName}, {userName.ToUpperInvariant()}, false,
                    false, false, true, 0, 'S21 User', 'ACTIVE', now(), now())
            """);
        return userId;
    }
}
