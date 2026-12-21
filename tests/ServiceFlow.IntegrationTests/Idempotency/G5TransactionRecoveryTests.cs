using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5TransactionRecoveryTests
{
    [PostgresFact]
    public async Task Artificial_lock_key_collision_causes_only_busy_never_wrong_replay_or_second_effect()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var firstRequest = harness.CreateRequest("g5-collision-first-0001", "{\"name\":\"First\"}");
        var secondRequest = harness.CreateRequest("g5-collision-second-001", "{\"name\":\"Second\"}");

        Assert.NotEqual(
            Convert.ToHexString(firstRequest.KeyHash),
            Convert.ToHexString(secondRequest.KeyHash));
        Assert.NotEqual(harness.ComputeLockKey(firstRequest), harness.ComputeLockKey(secondRequest));

        const long collidingLockKey = 4242424242424242L;
        var strategy = new FixedLockKeyStrategy(collidingLockKey);
        var firstBody = Encoding.UTF8.GetBytes("{\"first\":true}");
        var secondBody = Encoding.UTF8.GetBytes("{\"second\":true}");
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = harness.ExecuteAsync(
            firstRequest,
            async context =>
            {
                acquired.TrySetResult();
                await release.Task;
                var outcome = await harness.InsertCustomerAsync(context, "First collision");
                return outcome with { Body = firstBody };
            },
            strategy);

        G5Response? first = null;
        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var busy = await Assert.ThrowsAsync<G5Exception>(
                () => harness.ExecuteAsync(secondRequest, null, strategy));
            Assert.Equal(503, busy.StatusCode);
            Assert.Equal("idempotency_key_busy", busy.Code);
            Assert.Equal(1, busy.RetryAfterSeconds);
            Assert.Equal(before, await harness.CountCustomersAsync());
            Assert.Equal(0, await harness.CountRecordsAsync());
        }
        finally
        {
            release.TrySetResult();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.NotNull(first);
        Assert.False(first.Replayed);
        Assert.Equal(firstBody, first.Body);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var second = await harness.ExecuteAsync(
            secondRequest,
            async context =>
            {
                var outcome = await harness.InsertCustomerAsync(context, "Second collision");
                return outcome with { Body = secondBody };
            },
            strategy);

        Assert.False(second.Replayed);
        Assert.Equal(secondBody, second.Body);
        Assert.NotEqual(first.Body, second.Body);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(2, await harness.CountRecordsAsync());

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using (var distinct = new NpgsqlCommand(
                         "SELECT count(DISTINCT key_hash)::int FROM client_idempotency_records",
                         connection))
        {
            Assert.Equal(2, (int)(await distinct.ExecuteScalarAsync() ?? 0));
        }

        await using (var firstRecord = new NpgsqlCommand(
                         "SELECT count(*)::int FROM client_idempotency_records WHERE key_hash = @hash",
                         connection))
        {
            firstRecord.Parameters.AddWithValue("hash", firstRequest.KeyHash);
            Assert.Equal(1, (int)(await firstRecord.ExecuteScalarAsync() ?? 0));
        }

        await using (var secondRecord = new NpgsqlCommand(
                         "SELECT count(*)::int FROM client_idempotency_records WHERE key_hash = @hash",
                         connection))
        {
            secondRecord.Parameters.AddWithValue("hash", secondRequest.KeyHash);
            Assert.Equal(1, (int)(await secondRecord.ExecuteScalarAsync() ?? 0));
        }
    }

    [PostgresFact]
    public async Task Conflict_after_business_insert_rolls_back_business_row_before_replay()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-23505-replay-00001");
        var competitorBody = Encoding.UTF8.GetBytes("{\"competitor\":true}");
        const string competitorLocation = "/api/v1/customers/11111111-1111-1111-1111-111111111111";
        var attempts = 0;

        var response = await harness.ExecuteAsync(request, async context =>
        {
            attempts++;
            await harness.InsertCompetingRecordAsync(
                request,
                responseBody: competitorBody,
                location: competitorLocation);
            return await harness.InsertCustomerAsync(context, "Rolled back");
        });

        Assert.Equal(1, attempts);
        Assert.True(response.Replayed);
        Assert.Equal(201, response.StatusCode);
        Assert.Equal(competitorBody, response.Body);
        Assert.Contains(response.Headers, header => header.Name == "Location" && header.Value == competitorLocation);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Conflict_with_active_record_does_not_reexecute_business_command()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var storedBody = Encoding.UTF8.GetBytes("{\"active\":\"replay\"}");

        var replayRequest = harness.CreateRequest("g5-23505-active-replay");
        var replayAttempts = 0;

        var replay = await harness.ExecuteAsync(replayRequest, async context =>
        {
            replayAttempts++;
            await harness.InsertCompetingRecordAsync(replayRequest, responseBody: storedBody);
            return await harness.InsertCustomerAsync(context, "Rolled back replay");
        });

        Assert.Equal(1, replayAttempts);
        Assert.True(replay.Replayed);
        Assert.Equal(storedBody, replay.Body);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var conflictRequest = harness.CreateRequest("g5-23505-active-conflict");
        var otherRequest = harness.CreateRequest("g5-23505-active-conflict", "{\"name\":\"Other\"}");
        var conflictAttempts = 0;

        var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(conflictRequest, async context =>
        {
            conflictAttempts++;
            await harness.InsertCompetingRecordAsync(
                conflictRequest,
                fingerprint: otherRequest.Fingerprint,
                responseBody: storedBody);
            return await harness.InsertCustomerAsync(context, "Rolled back conflict");
        }));

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal("idempotency_key_conflict", exception.Code);
        Assert.Equal(1, conflictAttempts);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(2, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Conflict_with_expired_record_deletes_it_and_reexecutes_business_command_once()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-23505-expired-0001");
        var staleBody = Encoding.UTF8.GetBytes("{\"stale\":true}");
        var retryBody = Encoding.UTF8.GetBytes("{\"attempt\":2}");
        var attempts = 0;

        var response = await harness.ExecuteAsync(request, async context =>
        {
            attempts++;

            if (attempts == 1)
            {
                await harness.InsertCompetingRecordAsync(request, expired: true, responseBody: staleBody);
                return await harness.InsertCustomerAsync(context, "Attempt1");
            }

            var retry = await harness.InsertCustomerAsync(context, "Attempt2");
            return retry with { Body = retryBody };
        });

        Assert.Equal(2, attempts);
        Assert.False(response.Replayed);
        Assert.Equal(201, response.StatusCode);
        Assert.Equal(retryBody, response.Body);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using (var nameCommand = new NpgsqlCommand(
                         "SELECT name FROM customers WHERE name LIKE 'Attempt%'",
                         connection))
        {
            var name = await nameCommand.ExecuteScalarAsync();
            Assert.NotNull(name);
            Assert.StartsWith("Attempt2", (string)name!);
        }

        await using (var countCommand = new NpgsqlCommand(
                         "SELECT count(*)::int FROM customers WHERE name LIKE 'Attempt%'",
                         connection))
        {
            Assert.Equal(1, (int)(await countCommand.ExecuteScalarAsync() ?? 0));
        }

        await using (var recordCommand = new NpgsqlCommand(
                         "SELECT response_status, response_body FROM client_idempotency_records",
                         connection))
        {
            await using var reader = await recordCommand.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(201, reader.GetInt32(0));
            var body = reader.GetFieldValue<byte[]>(1);
            Assert.Equal(retryBody, body);
            Assert.DoesNotContain("stale", Encoding.UTF8.GetString(body));
        }
    }

    [PostgresFact]
    public async Task Non_g5_unique_violation_is_not_classified_as_idempotency_conflict()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-other-unique-0001");
        var beforeCustomers = await harness.CountCustomersAsync();

        var exception = await Assert.ThrowsAsync<PostgresException>(() => harness.ExecuteAsync(request, async context =>
        {
            await harness.InsertCustomerAsync(context, "Rolled back by other unique");
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
                 VALUES ({Guid.NewGuid()}, 'G5-HQ', 'Duplicate branch code', 'UTC', true, now())
                 """);
            return G5CommandOutcome.Created(
                Encoding.UTF8.GetBytes("{\"created\":true}"),
                Guid.NewGuid(),
                "customer",
                "/api/v1/customers/22222222-2222-2222-2222-222222222222");
        }));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Equal("ux_branches_code", exception.ConstraintName);
        Assert.Equal(beforeCustomers, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Savepoint_rollback_keeps_advisory_lock_until_transaction_ends()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-savepoint-lock-0001");
        var lockKey = harness.ComputeLockKey(request);
        var attempts = 0;
        var firstAttemptLockFree = true;
        var secondAttemptLockFree = true;

        var response = await harness.ExecuteAsync(request, async context =>
        {
            attempts++;
            var lockAvailable = await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey);

            if (attempts == 1)
            {
                firstAttemptLockFree = lockAvailable;
                await harness.InsertCompetingRecordAsync(request, expired: true);
                return await harness.InsertCustomerAsync(context, "Attempt1");
            }

            secondAttemptLockFree = lockAvailable;
            return await harness.InsertCustomerAsync(context, "Attempt2");
        });

        Assert.Equal(2, attempts);
        Assert.False(firstAttemptLockFree);
        Assert.False(secondAttemptLockFree);
        Assert.False(response.Replayed);
        Assert.True(await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey));
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    private sealed class FixedLockKeyStrategy : IG5LockKeyStrategy
    {
        private readonly long _lockKey;

        public FixedLockKeyStrategy(long lockKey)
        {
            _lockKey = lockKey;
        }

        public long Compute(G5CommandRequest request) => _lockKey;
    }
}
