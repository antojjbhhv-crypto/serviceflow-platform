using System.Data;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5LockTimeoutTests
{
    [PostgresFact]
    public async Task Per_attempt_lock_timeout_allows_sequential_waits_and_rejects_long_wait()
    {
        await using var harness = await G5Harness.CreateAsync();
        var connectionString = harness.ConnectionString;
        var request = harness.CreateRequest("g5-lock-timeout-71-0001", userId: harness.SecondUserId);
        var before = await harness.CountCustomersAsync();

        await using var usersLocker = new NpgsqlConnection(connectionString);
        await using var branchesLocker = new NpgsqlConnection(connectionString);
        await usersLocker.OpenAsync();
        await branchesLocker.OpenAsync();
        await using var usersTransaction = await usersLocker.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await using var branchesTransaction = await branchesLocker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        await using (var lockUser = new NpgsqlCommand(
                         "SELECT id FROM users WHERE id = @user_id FOR UPDATE",
                         usersLocker,
                         usersTransaction))
        {
            lockUser.Parameters.AddWithValue("user_id", harness.SecondUserId);
            await lockUser.ExecuteScalarAsync();
        }

        await using (var lockBranch = new NpgsqlCommand(
                         "SELECT id FROM branches WHERE id = @branch_id FOR UPDATE",
                         branchesLocker,
                         branchesTransaction))
        {
            lockBranch.Parameters.AddWithValue("branch_id", harness.BranchId);
            await lockBranch.ExecuteScalarAsync();
        }

        var stopwatch = Stopwatch.StartNew();
        var g5Task = Task.Run(() => harness.ExecuteAsync(
            request,
            ctx => harness.InsertCustomerAsync(ctx, "Created71", CancellationToken.None, branchId: harness.BranchId)));

        await WaitForLockWaitAsync(connectionString, "%FROM users%FOR SHARE%");
        await Task.Delay(1300);
        await usersTransaction.RollbackAsync();

        await WaitForLockWaitAsync(connectionString, "%FROM branches%FOR SHARE%");
        await Task.Delay(1300);
        await branchesTransaction.RollbackAsync();

        var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
        stopwatch.Stop();

        Assert.False(response.Replayed);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(2500), $"Elapsed {stopwatch.Elapsed}");
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var timedOutRequest = harness.CreateRequest("g5-lock-timeout-71-0002", userId: harness.SecondUserId);

        await using (var longLocker = new NpgsqlConnection(connectionString))
        {
            await longLocker.OpenAsync();
            await using var longTransaction = await longLocker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await using (var lockBranch = new NpgsqlCommand(
                             "SELECT id FROM branches WHERE id = @branch_id FOR UPDATE",
                             longLocker,
                             longTransaction))
            {
                lockBranch.Parameters.AddWithValue("branch_id", harness.BranchId);
                await lockBranch.ExecuteScalarAsync();
            }

            var timedStopwatch = Stopwatch.StartNew();
            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(
                timedOutRequest,
                ctx => harness.InsertCustomerAsync(ctx, "Created71timed", CancellationToken.None, branchId: harness.BranchId)));
            timedStopwatch.Stop();

            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("concurrent_update", exception.Code);
            Assert.Equal(1, exception.RetryAfterSeconds);
            Assert.True(
                timedStopwatch.Elapsed >= TimeSpan.FromSeconds(1.8) && timedStopwatch.Elapsed < TimeSpan.FromSeconds(6),
                $"Elapsed {timedStopwatch.Elapsed}");

            await longTransaction.RollbackAsync();
        }

        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var retry = await harness.ExecuteAsync(
            timedOutRequest,
            ctx => harness.InsertCustomerAsync(ctx, "Created71retry", CancellationToken.None, branchId: harness.BranchId));
        Assert.False(retry.Replayed);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(2, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Set_local_lock_timeout_zero_after_pre_advisory_for_branch_and_global_and_restores_session_setting()
    {
        await using var harness = await G5Harness.CreateAsync();
        var connectionString = harness.ConnectionString;

        await AssertLongCommandWaitSucceedsAsync(
            harness,
            harness.CreateRequest("g5-lt72-branch-0001", userId: harness.SecondUserId),
            "Branch72");

        await AssertLongCommandWaitSucceedsAsync(
            harness,
            harness.CreateRequest("g5-lt72-global-0001", scope: G5Scope.Global),
            "Global72");

        var globalPreAdvisoryRequest = harness.CreateRequest(
            "g5-lt72-global-pre-0001",
            scope: G5Scope.Global,
            userId: harness.SecondUserId);

        await using (var userLocker = new NpgsqlConnection(connectionString))
        {
            await userLocker.OpenAsync();
            await using var userTransaction = await userLocker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await using (var lockUser = new NpgsqlCommand(
                             "SELECT id FROM users WHERE id = @user_id FOR UPDATE",
                             userLocker,
                             userTransaction))
            {
                lockUser.Parameters.AddWithValue("user_id", harness.SecondUserId);
                await lockUser.ExecuteScalarAsync();
            }

            var sw = Stopwatch.StartNew();
            var preAdvisory = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(globalPreAdvisoryRequest));
            sw.Stop();

            Assert.Equal(503, preAdvisory.StatusCode);
            Assert.Equal("concurrent_update", preAdvisory.Code);
            Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(1.8), $"Elapsed {sw.Elapsed}");

            await userTransaction.RollbackAsync();
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var set = new NpgsqlCommand("SET lock_timeout = '1500ms'", connection))
        {
            await set.ExecuteNonQueryAsync();
        }

        await using (var context = CreateContextOnConnection(connection))
        {
            var service = new G5IdempotencyService(context, NullLogger<G5IdempotencyService>.Instance);

            var commitRequest = harness.CreateRequest("g5-lt72-session-commit-0001", userId: harness.SecondUserId);
            var response = await service.ExecuteAsync(
                commitRequest,
                ct => harness.InsertCustomerAsync(context, "Session72commit", ct, branchId: harness.BranchId));
            Assert.False(response.Replayed);
            Assert.Equal("1500ms", await ShowAsync(connection, "lock_timeout"));

            var rollbackRequest = harness.CreateRequest("g5-lt72-session-rollback-0001", userId: Guid.NewGuid());
            var rollback = await Assert.ThrowsAsync<G5Exception>(() => service.ExecuteAsync(
                rollbackRequest,
                ct => harness.InsertCustomerAsync(context, "Session72rollback", ct, branchId: harness.BranchId)));
            Assert.Equal(401, rollback.StatusCode);
            Assert.Equal("1500ms", await ShowAsync(connection, "lock_timeout"));
        }
    }

    [PostgresFact]
    public async Task Statement_timeout_57014_is_reported_as_general_error_not_concurrent_update()
    {
        await using var harness = await G5Harness.CreateAsync();
        var connectionString = harness.ConnectionString;
        var before = await harness.CountCustomersAsync();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var set = new NpgsqlCommand("SET statement_timeout = '500ms'", connection))
        {
            await set.ExecuteNonQueryAsync();
        }

        await using var locker = new NpgsqlConnection(connectionString);
        await locker.OpenAsync();
        await using var lockerTransaction = await locker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        await using (var lockCustomer = new NpgsqlCommand(
                         "SELECT id FROM customers WHERE id = @customer_id FOR UPDATE",
                         locker,
                         lockerTransaction))
        {
            lockCustomer.Parameters.AddWithValue("customer_id", harness.CustomerId);
            await lockCustomer.ExecuteScalarAsync();
        }

        await using (var context = CreateContextOnConnection(connection))
        {
            var service = new G5IdempotencyService(context, NullLogger<G5IdempotencyService>.Instance);
            var request = harness.CreateRequest("g5-lt72-statement-timeout-0001", userId: harness.SecondUserId);

            var exception = await Assert.ThrowsAsync<PostgresException>(() => service.ExecuteAsync(
                request,
                async ct =>
                {
                    await context.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM customers WHERE id = {harness.CustomerId} FOR UPDATE",
                        ct);
                    return await harness.InsertCustomerAsync(context, "Timeout72", ct, branchId: harness.BranchId);
                }));

            Assert.Equal("57014", exception.SqlState);
            Assert.IsNotType<G5Exception>(exception);
        }

        await lockerTransaction.RollbackAsync();

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    private static async Task AssertLongCommandWaitSucceedsAsync(
        G5Harness harness,
        G5CommandRequest request,
        string label)
    {
        await using var locker = new NpgsqlConnection(harness.ConnectionString);
        await locker.OpenAsync();
        await using var lockerTransaction = await locker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        await using (var lockCustomer = new NpgsqlCommand(
                         "SELECT id FROM customers WHERE id = @customer_id FOR UPDATE",
                         locker,
                         lockerTransaction))
        {
            lockCustomer.Parameters.AddWithValue("customer_id", harness.CustomerId);
            await lockCustomer.ExecuteScalarAsync();
        }

        var stopwatch = Stopwatch.StartNew();
        var g5Task = Task.Run(() => harness.ExecuteAsync(
            request,
            async ctx =>
            {
                await ctx.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM customers WHERE id = {harness.CustomerId} FOR UPDATE");
                return await harness.InsertCustomerAsync(ctx, label, CancellationToken.None, branchId: harness.BranchId);
            }));

        await Task.Delay(2500);
        await lockerTransaction.RollbackAsync();

        var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
        stopwatch.Stop();

        Assert.False(response.Replayed);
        Assert.True(stopwatch.Elapsed >= TimeSpan.FromMilliseconds(2400), $"Elapsed {stopwatch.Elapsed}");
        Assert.Equal(
            1,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM customers WHERE name LIKE '{label}%'"));
    }

    private static ServiceFlowDbContext CreateContextOnConnection(NpgsqlConnection connection) =>
        new(new DbContextOptionsBuilder<ServiceFlowDbContext>().UseNpgsql(connection).Options);

    private static async Task<string> ShowAsync(NpgsqlConnection connection, string setting)
    {
        await using var command = new NpgsqlCommand($"SHOW {setting}", connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static async Task WaitForLockWaitAsync(
        string connectionString,
        string queryPattern,
        int timeoutMilliseconds = 8000)
    {
        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*)::int
                FROM pg_stat_activity
                WHERE datname = current_database()
                  AND state = 'active'
                  AND wait_event_type = 'Lock'
                  AND query ILIKE @pattern
                """,
                connection);
            command.Parameters.AddWithValue("pattern", queryPattern);
            var waiting = (int)(await command.ExecuteScalarAsync() ?? 0);

            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(40);
        }

        throw new TimeoutException($"No backend is waiting on a lock matching '{queryPattern}'.");
    }

    private static async Task<int> CountAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }
}
