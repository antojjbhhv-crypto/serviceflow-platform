using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Operations;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class AssetConcurrencyIntegrationTests
{
    [PostgresFact]
    public async Task Retire_waits_for_create_request_and_rejects_when_request_committed()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (customerId, assetId, userId) = await SeedAsync(context1);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        var created = await CreateService(context1, userId).CreateServiceRequestAsync(
            new CreateServiceRequestRequest(customerId, assetId, "Concurrent request", ServicePriority.Normal),
            CancellationToken.None);
        Assert.Equal(assetId, created.AssetId);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextRetire = database.CreateContext();
        var retirePid = await GetBackendPidAsync(contextRetire);
        var retireTask = CreateService(contextRetire, userId)
            .RetireAssetAsync(assetId, "Concurrent retire", CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, retirePid, blockerPid);
        Assert.False(retireTask.IsCompleted);

        await transaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => retireTask);
        Assert.Contains("active service requests", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        var status = await verification.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM assets WHERE id = {assetId}")
            .SingleAsync();
        Assert.Equal("ACTIVE", status);
        Assert.Equal(1, await verification.ServiceRequests.CountAsync(request => request.AssetId == assetId));
    }

    [PostgresFact]
    public async Task Create_request_waits_for_retire_and_rejects_retired_asset_after_commit()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (customerId, assetId, userId) = await SeedAsync(context1);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        var retired = await CreateService(context1, userId)
            .RetireAssetAsync(assetId, "Retire first", CancellationToken.None);
        Assert.Equal("RETIRED", retired.Status);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextCreate = database.CreateContext();
        var createPid = await GetBackendPidAsync(contextCreate);
        var createTask = CreateService(contextCreate, userId).CreateServiceRequestAsync(
            new CreateServiceRequestRequest(customerId, assetId, "After retire", ServicePriority.Normal),
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, createPid, blockerPid);
        Assert.False(createTask.IsCompleted);

        await transaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => createTask);
        Assert.Contains("Retired asset", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        Assert.Equal(0, await verification.ServiceRequests.CountAsync(request => request.AssetId == assetId));
        var status = await verification.Database
            .SqlQuery<string>($"SELECT status AS \"Value\" FROM assets WHERE id = {assetId}")
            .SingleAsync();
        Assert.Equal("RETIRED", status);
    }

    private static async Task<(Guid CustomerId, Guid AssetId, Guid UserId)> SeedAsync(ServiceFlowDbContext context)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var email = "s24-" + userId.ToString("N") + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"S24-" + branchId.ToString("N")[..8]}, 'S24 Concurrency Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {email}, {email.ToUpperInvariant()}, {userId.ToString("N")}, {userId.ToString("N").ToUpperInvariant()}, false, false, false, true, 0, 'S24 User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'S24 Customer', 'Owner', '+1', 's24@test', 'Address', 'company', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'S24 Asset', 'Acme', 'M1', {"SN-S24-" + assetId.ToString("N")}, NULL, NULL, 'HQ', '', 'ACTIVE', now());
             """);
        return (customerId, assetId, userId);
    }

    private static OperationsService CreateService(ServiceFlowDbContext context, Guid userId) =>
        new(
            new OperationsRepository(context),
            new EfTransactionRunner(context),
            new TestCurrentUser(userId),
            new TestInventoryClient());

    private static async Task<int> GetBackendPidAsync(ServiceFlowDbContext context)
    {
        await context.Database.OpenConnectionAsync();
        return await context.Database
            .SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"")
            .SingleAsync();
    }

    private static async Task WaitUntilBlockedByAsync(string connectionString, int blockedPid, int blockerPid)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (true)
        {
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand(
                    """
                    WITH RECURSIVE blockers(pid) AS (
                        SELECT unnest(pg_blocking_pids(@blocked))
                        UNION
                        SELECT unnest(pg_blocking_pids(blockers.pid))
                        FROM blockers
                    )
                    SELECT EXISTS (SELECT 1 FROM blockers WHERE pid = @blocker)
                    """,
                    connection);
                command.Parameters.AddWithValue("blocked", blockedPid);
                command.Parameters.AddWithValue("blocker", blockerPid);

                if ((bool)(await command.ExecuteScalarAsync() ?? false))
                {
                    return;
                }
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"PostgreSQL backend {blockedPid} did not start waiting for backend {blockerPid}.");
            }

            await Task.Delay(25);
        }
    }

    private sealed class TestCurrentUser : ICurrentUser
    {
        public TestCurrentUser(Guid userId)
        {
            UserId = userId;
        }

        public Guid? UserId { get; }

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles { get; } = new[] { "Administrator" };
    }

    private sealed class TestInventoryClient : IInventoryClient
    {
        public Task<InventoryReservationResult> ReserveAsync(
            InventoryReservationRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ReleaseAsync(string reservationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
