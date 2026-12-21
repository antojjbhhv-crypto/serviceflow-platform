using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5LockingTests
{
    [PostgresFact]
    public async Task Same_key_and_body_is_busy_while_first_request_is_in_flight()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-busy-same-key-0001");
        var before = await harness.CountCustomersAsync();
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task;
            return await harness.InsertCustomerAsync(context, "First");
        });

        G5Response? first = null;
        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("idempotency_key_busy", exception.Code);
            Assert.Equal(1, exception.RetryAfterSeconds);
        }
        finally
        {
            release.TrySetResult();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.NotNull(first);
        Assert.False(first.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Same_key_with_other_body_is_busy_not_conflict_while_first_request_is_in_flight()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-busy-other-key-0001", "{\"name\":\"First\"}");
        var other = harness.CreateRequest("g5-busy-other-key-0001", "{\"name\":\"Second\"}");
        var before = await harness.CountCustomersAsync();
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task;
            return await harness.InsertCustomerAsync(context, "First");
        });

        G5Response? first = null;
        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(other));
            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("idempotency_key_busy", exception.Code);
            Assert.Equal(1, exception.RetryAfterSeconds);
        }
        finally
        {
            release.TrySetResult();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.NotNull(first);
        Assert.False(first.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Completed_request_replays_without_second_effect()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-replay-key-0000001");
        var before = await harness.CountCustomersAsync();

        var first = await harness.ExecuteAsync(request);
        var second = await harness.ExecuteAsync(request);

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal(first.Body, second.Body);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Completed_request_with_other_body_conflicts()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-conflict-key-000001", "{\"name\":\"First\"}");
        var other = harness.CreateRequest("g5-conflict-key-000001", "{\"name\":\"Second\"}");
        var before = await harness.CountCustomersAsync();

        await harness.ExecuteAsync(request);
        var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(other));

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal("idempotency_key_conflict", exception.Code);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Different_keys_are_not_blocked_by_each_other()
    {
        await using var harness = await G5Harness.CreateAsync();
        var firstRequest = harness.CreateRequest("g5-different-key-0001");
        var secondRequest = harness.CreateRequest("g5-different-key-0002");
        var before = await harness.CountCustomersAsync();
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = harness.ExecuteAsync(firstRequest, async context =>
        {
            acquired.TrySetResult();
            await release.Task;
            return await harness.InsertCustomerAsync(context, "First");
        });

        G5Response? first = null;
        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var second = await harness.ExecuteAsync(secondRequest).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(second.Replayed);
        }
        finally
        {
            release.TrySetResult();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.NotNull(first);
        Assert.False(first.Replayed);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(2, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Same_key_is_independent_across_users_branches_and_global_scope()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        var otherUser = harness.CreateRequest(
            "g5-scope-key-0000001",
            userId: harness.SecondUserId,
            customerId: harness.CustomerId,
            branchId: harness.BranchId);
        var otherBranch = harness.CreateRequest(
            "g5-scope-key-0000001",
            customerId: harness.CustomerBId,
            branchId: harness.BranchBId);
        var global = harness.CreateRequest(
            "g5-scope-key-0000001",
            scope: G5Scope.Global);

        var arrived = 0;
        var allArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<G5CommandOutcome> WaitAndInsertAsync(
            ServiceFlowDbContext context,
            string label,
            Guid branchId)
        {
            if (Interlocked.Increment(ref arrived) == 3)
            {
                allArrived.TrySetResult();
            }

            await allArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return await harness.InsertCustomerAsync(context, label, branchId: branchId);
        }

        var tasks = new[]
        {
            harness.ExecuteAsync(otherUser, context => WaitAndInsertAsync(context, "Other user", harness.BranchId)),
            harness.ExecuteAsync(otherBranch, context => WaitAndInsertAsync(context, "Branch B", harness.BranchBId)),
            harness.ExecuteAsync(global, context => WaitAndInsertAsync(context, "Global", harness.BranchId))
        };

        G5Response[] results;
        try
        {
            results = await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            allArrived.TrySetResult();
            try
            {
                await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch
            {
            }
        }

        Assert.All(results, response => Assert.False(response.Replayed));
        Assert.Equal(before + 3, await harness.CountCustomersAsync());
        Assert.Equal(3, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Expired_record_allows_new_capture_and_concurrent_request_is_busy()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-expired-key-000001");
        var before = await harness.CountCustomersAsync();

        await harness.ExecuteAsync(request);
        await harness.ExpireRecordsAsync();

        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTask = harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task;
            return await harness.InsertCustomerAsync(context, "After expiry");
        });

        G5Response? first = null;
        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("idempotency_key_busy", exception.Code);
        }
        finally
        {
            release.TrySetResult();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.NotNull(first);
        Assert.False(first.Replayed);
        var replay = await harness.ExecuteAsync(request);
        Assert.True(replay.Replayed);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Rolled_back_request_leaves_no_record_and_can_be_retried()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-rollback-key-000001");
        var before = await harness.CountCustomersAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.ExecuteAsync(request, _ => throw new InvalidOperationException("business failure")));

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());

        var retry = await harness.ExecuteAsync(request);
        Assert.False(retry.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Advisory_lock_is_released_after_commit_and_rollback()
    {
        await using var harness = await G5Harness.CreateAsync();
        var committed = harness.CreateRequest("g5-release-commit-0001");
        var failed = harness.CreateRequest("g5-release-rollback-01");

        await harness.ExecuteAsync(committed);
        var replay = await harness.ExecuteAsync(committed);
        Assert.True(replay.Replayed);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.ExecuteAsync(failed, _ => throw new InvalidOperationException("business failure")));
        var retried = await harness.ExecuteAsync(failed);
        Assert.False(retried.Replayed);
    }

    [PostgresFact]
    public async Task Pre_advisory_lock_timeout_is_concurrent_update()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-pre-advisory-key-001");
        var before = await harness.CountCustomersAsync();

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var lockCommand = new NpgsqlCommand(
            "SELECT id FROM users WHERE id = @id FOR UPDATE",
            connection,
            transaction))
        {
            lockCommand.Parameters.AddWithValue("id", harness.UserId);
            await lockCommand.ExecuteScalarAsync();
        }

        try
        {
            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("concurrent_update", exception.Code);
            Assert.Equal(1, exception.RetryAfterSeconds);
            Assert.Equal(before, await harness.CountCustomersAsync());
            Assert.Equal(0, await harness.CountRecordsAsync());
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }
}
