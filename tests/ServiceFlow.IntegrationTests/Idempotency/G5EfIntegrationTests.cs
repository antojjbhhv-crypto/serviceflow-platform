using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5EfIntegrationTests
{
    [PostgresFact]
    public async Task After_23505_old_tracker_is_cleared_and_new_context_uses_same_connection_and_transaction()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-ef-after-23505-001");
        var retryBody = Encoding.UTF8.GetBytes("{\"retry\":true}");
        var attempts = 0;
        var trackerWasCleared = false;
        var sameConnection = false;
        var sameTransaction = false;
        var hasAmbientTransaction = false;
        var connectionStayedOpen = false;

        var response = await harness.ExecuteAsync(request, async context =>
        {
            attempts++;

            if (attempts == 1)
            {
                context.Customers.Add(CreateCustomer(harness.BranchId, "EF Attempt1"));
                await harness.InsertCompetingRecordAsync(
                    request,
                    expired: true,
                    responseBody: Encoding.UTF8.GetBytes("{\"stale\":true}"));
                return G5CommandOutcome.Created(
                    Encoding.UTF8.GetBytes("{\"attempt\":1}"),
                    Guid.NewGuid(),
                    "customer",
                    "/api/v1/customers/33333333-3333-3333-3333-333333333333");
            }

            trackerWasCleared = context.ChangeTracker.Entries().Count() == 0;
            var connection = context.Database.GetDbConnection();
            var transaction = context.Database.CurrentTransaction!.GetDbTransaction();

            var options = CreateOptions(connection);
            Customer retryCustomer;

            await using (var fresh = new ServiceFlowDbContext(options))
            {
                await fresh.Database.UseTransactionAsync(transaction, CancellationToken.None);
                sameConnection = ReferenceEquals(fresh.Database.GetDbConnection(), connection);
                sameTransaction = ReferenceEquals(fresh.Database.CurrentTransaction?.GetDbTransaction(), transaction);
                hasAmbientTransaction = fresh.Database.CurrentTransaction is not null;
                retryCustomer = CreateCustomer(harness.BranchId, "EF Attempt2");
                fresh.Customers.Add(retryCustomer);
                await fresh.SaveChangesAsync();
            }

            connectionStayedOpen = connection.State == ConnectionState.Open && transaction.Connection is not null;

            return G5CommandOutcome.Created(
                retryBody,
                retryCustomer.Id,
                "customer",
                $"/api/v1/customers/{retryCustomer.Id}");
        });

        Assert.Equal(2, attempts);
        Assert.True(trackerWasCleared);
        Assert.True(sameConnection);
        Assert.True(sameTransaction);
        Assert.True(hasAmbientTransaction);
        Assert.True(connectionStayedOpen);
        Assert.False(response.Replayed);
        Assert.Equal(201, response.StatusCode);
        Assert.Equal(retryBody, response.Body);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
        Assert.True(await harness.TryAdvisoryLockFromSeparateConnectionAsync(harness.ComputeLockKey(request)));
    }

    [PostgresFact]
    public async Task Disposing_old_context_after_savepoint_rollback_keeps_connection_transaction_and_advisory_lock()
    {
        await using var harness = await G5Harness.CreateAsync();
        var initial = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-ef-savepoint-lock-1");
        var lockKey = harness.ComputeLockKey(request);

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        await using (var lockCommand = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(@lock_key)", connection, transaction))
        {
            lockCommand.Parameters.AddWithValue("lock_key", lockKey);
            Assert.True((bool)(await lockCommand.ExecuteScalarAsync() ?? false));
        }

        var options = CreateOptions(connection);

        await using (var oldContext = new ServiceFlowDbContext(options))
        {
            await oldContext.Database.UseTransactionAsync(transaction, CancellationToken.None);
            oldContext.Customers.Add(CreateCustomer(harness.BranchId, "Kept"));
            await oldContext.SaveChangesAsync();

            await using (var savepoint = new NpgsqlCommand("SAVEPOINT g5_business", connection, transaction))
            {
                await savepoint.ExecuteNonQueryAsync();
            }

            oldContext.Customers.Add(CreateCustomer(harness.BranchId, "Rolled back"));
            await oldContext.SaveChangesAsync();

            await using (var rollback = new NpgsqlCommand("ROLLBACK TO SAVEPOINT g5_business", connection, transaction))
            {
                await rollback.ExecuteNonQueryAsync();
            }

            oldContext.ChangeTracker.Clear();
        }

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.False(await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey));

        await using (var countCommand = new NpgsqlCommand("SELECT count(*)::int FROM customers", connection, transaction))
        {
            Assert.Equal(initial + 1, (int)(await countCommand.ExecuteScalarAsync() ?? 0));
        }

        await using (var freshContext = new ServiceFlowDbContext(options))
        {
            await freshContext.Database.UseTransactionAsync(transaction, CancellationToken.None);
            Assert.Same(transaction, freshContext.Database.CurrentTransaction?.GetDbTransaction());
            Assert.Equal(initial + 1, await freshContext.Customers.CountAsync());

            freshContext.Customers.Add(CreateCustomer(harness.BranchId, "Fresh context"));
            await freshContext.SaveChangesAsync();
        }

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.False(await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey));
        Assert.Equal(initial, await harness.CountCustomersAsync());

        await transaction.CommitAsync();

        Assert.Equal(initial + 2, await harness.CountCustomersAsync());
        Assert.True(await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey));
    }

    [PostgresFact]
    public async Task Transient_failure_rolls_back_and_client_retry_reacquires_lock_without_duplicate()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        await using (var probe = harness.CreateContext())
        {
            Assert.False(probe.Database.CreateExecutionStrategy().RetriesOnFailure);
        }

        var request = harness.CreateRequest("g5-transient-retry-0001");
        var lockKey = harness.ComputeLockKey(request);
        var attempts = 0;

        var exception = await Assert.ThrowsAsync<PostgresException>(() => harness.ExecuteAsync(request, async context =>
        {
            attempts++;
            await harness.InsertCustomerAsync(context, "Simulated transient");
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""DO $$ BEGIN RAISE EXCEPTION 'simulated transient failure' USING ERRCODE = '40001'; END $$;""");
            return G5CommandOutcome.Created(
                Encoding.UTF8.GetBytes("{\"created\":true}"),
                Guid.NewGuid(),
                "customer",
                "/api/v1/customers/44444444-4444-4444-4444-444444444444");
        }));

        Assert.Equal("40001", exception.SqlState);
        Assert.Equal(1, attempts);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
        Assert.True(await harness.TryAdvisoryLockFromSeparateConnectionAsync(lockKey));

        var retry = await harness.ExecuteAsync(request);
        Assert.False(retry.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var replay = await harness.ExecuteAsync(request);
        Assert.True(replay.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task External_effects_are_invisible_before_commit_and_disappear_on_savepoint_rollback()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var publisher = new OutboxPublisherSpy(harness.ConnectionString);
        var rolledBackRequest = harness.CreateRequest("g5-effects-rollback-01");
        var competitorBody = Encoding.UTF8.GetBytes("{\"competitor\":true}");
        var attempts = 0;
        var visibleCustomersDuringAttempt = -1;
        var publishedDuringAttempt = -1;

        var replay = await harness.ExecuteAsync(rolledBackRequest, async context =>
        {
            attempts++;
            await harness.InsertCustomerAsync(context, "Rolled back effects");
            await context.Database.ExecuteSqlInterpolatedAsync(
                $$"""
                 INSERT INTO audit_logs (id, user_id, action, entity_type, entity_id, details, created_at)
                 VALUES (gen_random_uuid(), {{harness.UserId}}, 'customer.created', 'Customer', {{harness.CustomerId}}, 'probe', now());

                 INSERT INTO outbox_events (id, type, payload, occurred_at)
                 VALUES (gen_random_uuid(), 'CustomerCreated', jsonb_build_object('probe', true), now());
                 """);

            visibleCustomersDuringAttempt = await harness.CountCustomersAsync();
            publishedDuringAttempt = await publisher.PollAndPublishAsync();

            await harness.InsertCompetingRecordAsync(rolledBackRequest, responseBody: competitorBody);
            return await harness.InsertCustomerAsync(context, "Rolled back effects 2");
        });

        Assert.Equal(1, attempts);
        Assert.Equal(before, visibleCustomersDuringAttempt);
        Assert.Equal(0, publishedDuringAttempt);
        Assert.True(replay.Replayed);
        Assert.Equal(0, await publisher.PollAndPublishAsync());
        Assert.Equal(0, publisher.PublishedCount);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountAsync("audit_logs"));
        Assert.Equal(0, await harness.CountAsync("outbox_events"));
        Assert.Equal(1, await harness.CountRecordsAsync());

        var committedRequest = harness.CreateRequest("g5-effects-commit-0001");
        var commitVisibleCustomers = -1;
        var publishedBeforeCommit = -1;

        var created = await harness.ExecuteAsync(committedRequest, async context =>
        {
            await harness.InsertCustomerAsync(context, "Committed effects");
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO outbox_events (id, type, payload, occurred_at)
                VALUES (gen_random_uuid(), 'CustomerCreated', jsonb_build_object('probe', true), now());
                """);

            commitVisibleCustomers = await harness.CountCustomersAsync();
            publishedBeforeCommit = await publisher.PollAndPublishAsync();

            return G5CommandOutcome.Created(
                Encoding.UTF8.GetBytes("{\"committed\":true}"),
                Guid.NewGuid(),
                "customer",
                "/api/v1/customers/55555555-5555-5555-5555-555555555555");
        });

        Assert.False(created.Replayed);
        Assert.Equal(before, commitVisibleCustomers);
        Assert.Equal(0, publishedBeforeCommit);
        Assert.Equal(0, publisher.PublishedCount);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountAsync("outbox_events"));
        Assert.Equal(0, await harness.CountAsync("outbox_events WHERE published_at IS NOT NULL"));

        Assert.Equal(1, await publisher.PollAndPublishAsync());
        Assert.Equal(1, publisher.PublishedCount);
        Assert.Equal(0, await publisher.PollAndPublishAsync());
        Assert.Equal(1, publisher.PublishedCount);
        Assert.Equal(1, await harness.CountAsync("outbox_events WHERE published_at IS NOT NULL"));
        Assert.Equal(2, await harness.CountRecordsAsync());
    }

    private sealed class OutboxPublisherSpy
    {
        private readonly string _connectionString;

        public OutboxPublisherSpy(string connectionString)
        {
            _connectionString = connectionString;
        }

        public int PublishedCount { get; private set; }

        public async Task<int> PollAndPublishAsync()
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            var ids = new List<Guid>();

            await using (var select = new NpgsqlCommand(
                             "SELECT id FROM outbox_events WHERE published_at IS NULL ORDER BY occurred_at, id",
                             connection))
            await using (var reader = await select.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    ids.Add(reader.GetGuid(0));
                }
            }

            foreach (var id in ids)
            {
                await using var mark = new NpgsqlCommand(
                    "UPDATE outbox_events SET published_at = clock_timestamp() WHERE id = @id",
                    connection);
                mark.Parameters.AddWithValue("id", id);
                await mark.ExecuteNonQueryAsync();
                PublishedCount++;
            }

            return ids.Count;
        }
    }

    private static Customer CreateCustomer(Guid branchId, string name) =>
        Customer.Create(
            branchId,
            name + " " + Guid.NewGuid().ToString("N"),
            "Owner",
            "+1",
            $"ef-{Guid.NewGuid():N}@test",
            "Test address");

    private static DbContextOptions<ServiceFlowDbContext> CreateOptions(System.Data.Common.DbConnection connection) =>
        new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql(
                connection,
                contextOwnsConnection: false,
                npgsql => npgsql.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;
}
