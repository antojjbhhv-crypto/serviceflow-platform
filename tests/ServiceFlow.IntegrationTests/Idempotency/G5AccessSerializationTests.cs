using System.Data;
using System.Net;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;
using Xunit.Sdk;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5AccessSerializationTests
{
    [PostgresFact]
    public async Task Additional_access_revocation_is_not_serialized_with_g5_and_does_not_cancel_current_command()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-revoke-access-01", branchId: harness.BranchBId);
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Access revocation", branchId: harness.BranchBId).ConfigureAwait(false);
        }));

        Task<int>? revokeTask = null;

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await using var connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            await using var delete = new NpgsqlCommand(
                "DELETE FROM user_branch_access WHERE user_id = @user_id AND branch_id = @branch_id",
                connection);
            delete.Parameters.AddWithValue("user_id", harness.UserId);
            delete.Parameters.AddWithValue("branch_id", harness.BranchBId);
            revokeTask = delete.ExecuteNonQueryAsync();

            Assert.Equal(1, await revokeTask.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.False(g5Task.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(completed.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var denied = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest("g5-revoke-access-02", branchId: harness.BranchBId)));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("branch_access_denied", denied.Code);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Primary_branch_reassignment_waits_for_g5_user_for_share_and_g5_reads_new_state()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-reassign-branch-01");
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Before reassignment").ConfigureAwait(false);
        }));

        Task? reassignTask = null;

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            reassignTask = ReassignPrimaryBranchAsync(harness.ConnectionString, harness.UserId, harness.BranchBId);
            await G5IdentityTests.WaitForLockWaiterAsync(harness.ConnectionString, TimeSpan.FromSeconds(5));
            Assert.False(reassignTask.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(completed.Replayed);
        await reassignTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var nextRequest = harness.CreateRequest("g5-reassign-branch-02");
        var next = await harness.ExecuteAsync(nextRequest, async context =>
            await harness.InsertCustomerAsync(context, "After reassignment", branchId: harness.BranchBId));

        Assert.False(next.Replayed);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(2, await harness.CountRecordsAsync());
        Assert.Equal(harness.BranchBId, await ReadRecordBranchAsync(harness.ConnectionString, nextRequest.KeyHash));
    }

    [PostgresFact]
    public async Task Branch_deactivation_waits_for_g5_branches_for_share_and_next_command_gets_branch_inactive()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-deactivate-branch-1", branchId: harness.BranchBId);
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Branch active", branchId: harness.BranchBId).ConfigureAwait(false);
        }));

        Task<int>? deactivateTask = null;
        NpgsqlConnection? connection = null;
        NpgsqlCommand? update = null;

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            update = new NpgsqlCommand(
                "UPDATE branches SET is_active = false WHERE id = @branch_id",
                connection);
            update.Parameters.AddWithValue("branch_id", harness.BranchBId);
            deactivateTask = update.ExecuteNonQueryAsync();

            await G5IdentityTests.WaitForLockWaiterAsync(harness.ConnectionString, TimeSpan.FromSeconds(5));
            Assert.False(deactivateTask.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        try
        {
            var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(completed.Replayed);
            Assert.Equal(1, await deactivateTask!.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            if (update is not null)
            {
                await update.DisposeAsync();
            }

            if (connection is not null)
            {
                await connection.DisposeAsync();
            }
        }

        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var inactive = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest("g5-deactivate-branch-2", branchId: harness.BranchBId)));
        Assert.Equal(409, inactive.StatusCode);
        Assert.Equal("branch_inactive", inactive.Code);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Early_exits_finish_transaction_and_release_locks_before_response()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string key = "g5-early-exit-key-001";

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        await AssertNoOpenSessionStateAsync(harness);

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        await AssertNoOpenSessionStateAsync(harness);

        using (var conflict = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag()),
                   key)))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal("idempotency_key_conflict", await G5HttpRequestValidationTests.ReadErrorCodeAsync(conflict));
        }

        await AssertNoOpenSessionStateAsync(harness);

        await harness.ExecuteSqlAsync(
            $"DELETE FROM user_branch_access WHERE user_id = '{harness.AdminUserId}' AND branch_id = '{harness.BranchId}'");

        try
        {
            using (var forbidden = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                       "/api/v1/customers",
                       G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag()),
                       "g5-early-exit-key-002")))
            {
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                Assert.Equal("branch_access_denied", await G5HttpRequestValidationTests.ReadErrorCodeAsync(forbidden));
            }

            await AssertNoOpenSessionStateAsync(harness);
        }
        finally
        {
            await harness.ExecuteSqlAsync(
                $"""
                 INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
                 VALUES ('{harness.AdminUserId}', '{harness.BranchId}', NULL, now())
                 """);
        }

        const string busyKey = "g5-early-exit-key-003";
        var lockKey = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            harness.AdminUserId,
            harness.BranchId,
            "POST",
            "/api/v1/customers",
            IdempotencyKey.ComputeHash(busyKey));

        await using (var holder = new NpgsqlConnection(harness.ConnectionString))
        {
            await holder.OpenAsync();
            int holderPid;
            await using (var pidCommand = new NpgsqlCommand("SELECT pg_backend_pid()", holder))
            {
                holderPid = (int)(await pidCommand.ExecuteScalarAsync() ?? 0);
            }

            await using var holderTransaction = await holder.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var hold = new NpgsqlCommand(
                             "SELECT pg_advisory_xact_lock(@lock_key)",
                             holder,
                             holderTransaction))
            {
                hold.Parameters.AddWithValue("lock_key", lockKey);
                await hold.ExecuteNonQueryAsync();
            }

            using (var busy = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                       "/api/v1/customers",
                       G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag()),
                       busyKey)))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
                Assert.Equal("idempotency_key_busy", await G5HttpRequestValidationTests.ReadErrorCodeAsync(busy));
            }

            var stateWithHolder = await ReadSessionStateAsync(harness.ConnectionString, holderPid);
            Assert.Equal(0, stateWithHolder.IdleInTransaction);
            Assert.Equal(0, stateWithHolder.AdvisoryLocks);

            await holderTransaction.RollbackAsync();
        }

        await AssertNoOpenSessionStateAsync(harness);
    }

    private static async Task AssertNoOpenSessionStateAsync(G5HttpHarness harness)
    {
        var state = await ReadSessionStateAsync(harness.ConnectionString);
        Assert.Equal(0, state.IdleInTransaction);
        Assert.Equal(0, state.AdvisoryLocks);
    }

    private static async Task<(int IdleInTransaction, int AdvisoryLocks)> ReadSessionStateAsync(
        string connectionString,
        int? excludePid = null)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        var exclusion = excludePid is null ? string.Empty : "AND pid <> @exclude_pid";
        var lockExclusion = excludePid is null ? string.Empty : "AND a.pid <> @exclude_pid";

        await using var idle = new NpgsqlCommand(
            $"""
             SELECT count(*)::int
             FROM pg_stat_activity
             WHERE datname = current_database()
               AND pid <> pg_backend_pid()
               AND state LIKE 'idle in transaction%'
               {exclusion}
             """,
            connection);
        if (excludePid is not null)
        {
            idle.Parameters.AddWithValue("exclude_pid", excludePid.Value);
        }

        var idleCount = (int)(await idle.ExecuteScalarAsync() ?? 0);

        await using var advisory = new NpgsqlCommand(
            $"""
             SELECT count(*)::int
             FROM pg_locks AS l
             INNER JOIN pg_stat_activity AS a ON a.pid = l.pid
             WHERE a.datname = current_database()
               AND a.pid <> pg_backend_pid()
               AND l.locktype = 'advisory'
               {lockExclusion}
             """,
            connection);
        if (excludePid is not null)
        {
            advisory.Parameters.AddWithValue("exclude_pid", excludePid.Value);
        }

        var advisoryCount = (int)(await advisory.ExecuteScalarAsync() ?? 0);

        return (idleCount, advisoryCount);
    }

    private static async Task ReassignPrimaryBranchAsync(string connectionString, Guid userId, Guid newBranchId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        await using (var lockUser = new NpgsqlCommand(
                         "SELECT id FROM users WHERE id = @user_id FOR UPDATE",
                         connection,
                         transaction))
        {
            lockUser.Parameters.AddWithValue("user_id", userId);
            await lockUser.ExecuteScalarAsync();
        }

        await using (var update = new NpgsqlCommand(
                         "UPDATE users SET branch_id = @branch_id, updated_at = clock_timestamp() WHERE id = @user_id",
                         connection,
                         transaction))
        {
            update.Parameters.AddWithValue("branch_id", newBranchId);
            update.Parameters.AddWithValue("user_id", userId);
            await update.ExecuteNonQueryAsync();
        }

        await using (var access = new NpgsqlCommand(
                         """
                         INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
                         VALUES (@user_id, @branch_id, NULL, now())
                         ON CONFLICT (user_id, branch_id) DO NOTHING
                         """,
                         connection,
                         transaction))
        {
            access.Parameters.AddWithValue("user_id", userId);
            access.Parameters.AddWithValue("branch_id", newBranchId);
            await access.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    private static async Task<Guid?> ReadRecordBranchAsync(string connectionString, byte[] keyHash)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT branch_id FROM client_idempotency_records WHERE key_hash = @key_hash",
            connection);
        command.Parameters.AddWithValue("key_hash", keyHash);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : (Guid)value;
    }
}
