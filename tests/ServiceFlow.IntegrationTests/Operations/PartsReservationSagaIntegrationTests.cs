using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Operations;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.Integration.OneC;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class PartsReservationSagaIntegrationTests
{
    [PostgresFact]
    public async Task Reserve_waits_for_work_order_lock_and_finalizes_reservation_with_parts_cost()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, partPrice, userId) = await SeedWorkOrderAsync(setup);

        await using var blocker = database.CreateContext();
        await using var transaction = await blocker.Database.BeginTransactionAsync();
        await blocker.Database
            .SqlQuery<int>($"""SELECT 1 AS "Value" FROM work_orders WHERE id = {workOrderId} FOR UPDATE""")
            .SingleAsync();
        var blockerPid = await GetBackendPidAsync(blocker);

        var inventory = new ControllableInventoryClient();
        await using var reserving = database.CreateContext();
        var reservingPid = await GetBackendPidAsync(reserving);
        var reserveTask = CreateService(reserving, Guid.NewGuid(), inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 2), CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, reservingPid, blockerPid);
        Assert.False(reserveTask.IsCompleted);
        Assert.Empty(inventory.ReserveRequests);
        Assert.Equal(0, await CountReservationsAsync(database, workOrderId));

        await transaction.CommitAsync();

        var reservation = await reserveTask;
        Assert.Equal("Reserved", reservation.Status);
        Assert.Equal(2, reservation.Quantity);
        Assert.Single(inventory.ReserveRequests);

        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.PartReservations.CountAsync(item => item.WorkOrderId == workOrderId));
        var stored = await verification.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == workOrderId);
        Assert.Equal(partPrice * 2, stored.PartsCost);
    }

    [PostgresFact]
    public async Task Concurrent_reserve_attempts_reuse_one_pending_reservation_and_request_id()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, partPrice, userId) = await SeedWorkOrderAsync(setup);

        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callCount = 0;
        var inventory = new ControllableInventoryClient
        {
            ReserveHandler = async (request, _) =>
            {
                if (Interlocked.Increment(ref callCount) == 1)
                {
                    firstEntered.TrySetResult();
                    await firstGate.Task;
                }

                return new InventoryReservationResult(
                    request.RequestId,
                    "reserved",
                    "1c-res-" + request.RequestId[^6..],
                    request.Items
                        .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity))
                        .ToArray(),
                    null);
            }
        };

        await using var firstContext = database.CreateContext();
        var firstTask = CreateService(firstContext, Guid.NewGuid(), inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 2), CancellationToken.None);

        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var secondContext = database.CreateContext();
        var second = await CreateService(secondContext, Guid.NewGuid(), inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 2), CancellationToken.None);
        Assert.Equal("Reserved", second.Status);

        firstGate.TrySetResult();
        var first = await firstTask;
        Assert.Equal("Reserved", first.Status);

        Assert.Equal(2, inventory.ReserveRequests.Count);
        Assert.Equal(inventory.ReserveRequests[0].RequestId, inventory.ReserveRequests[1].RequestId);

        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.PartReservations.CountAsync(item => item.WorkOrderId == workOrderId));
        var stored = await verification.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == workOrderId);
        Assert.Equal(partPrice * 2, stored.PartsCost);
    }

    [PostgresFact]
    public async Task Cancel_work_order_cancels_pending_and_releases_reserved_reservations()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);
        var otherPartId = await SeedPartAsync(setup, "RAM-016", 50m);
        var thirdPartId = await SeedPartAsync(setup, "FAN-120", 30m);

        var pendingId = Guid.NewGuid();
        var reservedId = Guid.NewGuid();
        var failedId = Guid.NewGuid();
        await setup.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO part_reservations (id, work_order_id, part_id, quantity, status, external_reservation_id, failure_reason, created_at, updated_at)
             VALUES ({pendingId}, {workOrderId}, {partId}, 1, 'Pending', '', '', now(), now()),
                    ({reservedId}, {workOrderId}, {otherPartId}, 2, 'Reserved', '1c-res-0001', '', now(), now()),
                    ({failedId}, {workOrderId}, {thirdPartId}, 1, 'Failed', '', 'no stock', now(), now());
             """);

        var inventory = new ControllableInventoryClient();
        await using var cancelContext = database.CreateContext();
        var cancelled = await CreateService(cancelContext, userId, inventory)
            .CancelWorkOrderAsync(
                workOrderId,
                new CancelWorkOrderRequest("Customer declined"),
                CancellationToken.None);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(new[] { "1c-res-0001" }, inventory.ReleaseRequests);

        await using var verification = database.CreateContext();
        var statuses = await verification.PartReservations
            .AsNoTracking()
            .Where(item => item.WorkOrderId == workOrderId)
            .ToDictionaryAsync(item => item.Id, item => item.Status);
        Assert.Equal(ReservationStatus.Cancelled, statuses[pendingId]);
        Assert.Equal(ReservationStatus.Released, statuses[reservedId]);
        Assert.Equal(ReservationStatus.Cancelled, statuses[failedId]);

        foreach (var action in new[]
                 {
                     "workorder.cancelled",
                     "part.reservation.cancelled",
                     "part.reservation.release_requested",
                     "part.reservation.released"
                 })
        {
            Assert.True(await verification.AuditLogs.AnyAsync(log => log.Action == action), action);
        }

        Assert.True(await verification.OutboxEvents.AnyAsync(item => item.Type == "WorkOrderCancelled"));
    }

    [PostgresFact]
    public async Task Cancel_work_order_records_release_failure_and_release_can_be_retried()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var reservedId = Guid.NewGuid();
        await setup.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO part_reservations (id, work_order_id, part_id, quantity, status, external_reservation_id, failure_reason, created_at, updated_at)
             VALUES ({reservedId}, {workOrderId}, {partId}, 1, 'Reserved', '1c-res-0002', '', now(), now())
             """);

        var inventory = new ControllableInventoryClient
        {
            ReleaseHandler = (_, _) => throw new HttpRequestException("1C unavailable")
        };

        await using var cancelContext = database.CreateContext();
        var cancelled = await CreateService(cancelContext, userId, inventory)
            .CancelWorkOrderAsync(
                workOrderId,
                new CancelWorkOrderRequest("Customer declined"),
                CancellationToken.None);

        Assert.Equal("Cancelled", cancelled.Status);

        await using (var verification = database.CreateContext())
        {
            var stored = await verification.PartReservations.AsNoTracking().SingleAsync(item => item.Id == reservedId);
            Assert.Equal(ReservationStatus.ReleaseFailed, stored.Status);
            Assert.True(await verification.AuditLogs.AnyAsync(log => log.Action == "part.reservation.release_failed"));
        }

        inventory.ReleaseHandler = null;
        await using var retryContext = database.CreateContext();
        var released = await CreateService(retryContext, userId, inventory)
            .ReleaseReservationAsync(reservedId, CancellationToken.None);

        Assert.Equal("Released", released.Status);
        Assert.Equal(2, inventory.ReleaseRequests.Count);
    }

    [PostgresFact]
    public async Task Late_inventory_confirmation_after_cancel_is_released_and_not_billed()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var reserveEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseReserve = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inventory = new ControllableInventoryClient
        {
            ReserveHandler = async (request, _) =>
            {
                reserveEntered.TrySetResult();
                await releaseReserve.Task;
                return new InventoryReservationResult(
                    request.RequestId,
                    "reserved",
                    "1c-res-late",
                    request.Items
                        .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity))
                        .ToArray(),
                    null);
            }
        };

        await using var reserveContext = database.CreateContext();
        var reserveTask = CreateService(reserveContext, Guid.NewGuid(), inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);

        await reserveEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var cancelContext = database.CreateContext();
        var cancelled = await CreateService(cancelContext, userId, inventory)
            .CancelWorkOrderAsync(
                workOrderId,
                new CancelWorkOrderRequest("Cancelled while waiting for 1C"),
                CancellationToken.None);
        Assert.Equal("Cancelled", cancelled.Status);

        releaseReserve.TrySetResult();
        var reservation = await reserveTask;

        Assert.Equal("Cancelled", reservation.Status);
        Assert.Equal(new[] { "1c-res-late" }, inventory.ReleaseRequests);

        await using var verification = database.CreateContext();
        var stored = await verification.PartReservations.AsNoTracking().SingleAsync(item => item.WorkOrderId == workOrderId);
        Assert.Equal(ReservationStatus.Cancelled, stored.Status);
        var order = await verification.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == workOrderId);
        Assert.Equal(0m, order.PartsCost);
        Assert.True(await verification.AuditLogs.AnyAsync(log => log.Action == "part.reservation.late_released"));
    }

    [PostgresFact]
    public async Task Failed_late_release_keeps_external_id_and_can_be_retried_without_reopening_cancelled_status()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var reserveEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseReserve = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inventory = new ControllableInventoryClient
        {
            ReserveHandler = async (request, _) =>
            {
                reserveEntered.TrySetResult();
                await releaseReserve.Task;
                return new InventoryReservationResult(
                    request.RequestId,
                    "reserved",
                    "1c-res-late-retry",
                    request.Items
                        .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity))
                        .ToArray(),
                    null);
            },
            ReleaseHandler = (_, _) => throw new HttpRequestException("1C release temporarily unavailable")
        };

        await using var reserveContext = database.CreateContext();
        var reserveTask = CreateService(reserveContext, Guid.NewGuid(), inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);

        await reserveEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));

        await using var cancelContext = database.CreateContext();
        var cancelled = await CreateService(cancelContext, userId, inventory)
            .CancelWorkOrderAsync(
                workOrderId,
                new CancelWorkOrderRequest("Cancelled while waiting for 1C"),
                CancellationToken.None);
        Assert.Equal("Cancelled", cancelled.Status);

        releaseReserve.TrySetResult();
        var reservation = await reserveTask;

        Assert.Equal("Cancelled", reservation.Status);
        Assert.Equal("1c-res-late-retry", reservation.ExternalReservationId);
        Assert.Equal(new[] { "1c-res-late-retry" }, inventory.ReleaseRequests);

        await using (var verification = database.CreateContext())
        {
            var stored = await verification.PartReservations.AsNoTracking()
                .SingleAsync(item => item.Id == reservation.Id);
            Assert.Equal(ReservationStatus.Cancelled, stored.Status);
            Assert.Equal("1c-res-late-retry", stored.ExternalReservationId);
            Assert.True(await verification.AuditLogs.AnyAsync(
                log => log.Action == "part.reservation.late_release_failed"));
        }

        inventory.ReleaseHandler = null;
        await using var retryContext = database.CreateContext();
        var retried = await CreateService(retryContext, userId, inventory)
            .ReleaseReservationAsync(reservation.Id, CancellationToken.None);

        Assert.Equal("Cancelled", retried.Status);
        Assert.Equal(string.Empty, retried.ExternalReservationId);
        Assert.Equal(new[] { "1c-res-late-retry", "1c-res-late-retry" }, inventory.ReleaseRequests);

        await using var finalVerification = database.CreateContext();
        var finalStored = await finalVerification.PartReservations.AsNoTracking()
            .SingleAsync(item => item.Id == reservation.Id);
        Assert.Equal(ReservationStatus.Cancelled, finalStored.Status);
        Assert.Equal(string.Empty, finalStored.ExternalReservationId);
        Assert.True(await finalVerification.AuditLogs.AnyAsync(
            log => log.Action == "part.reservation.late_released"));
    }

    [PostgresFact]
    public async Task Reservation_success_moves_started_order_and_request_to_waiting_parts_and_keeps_pair_valid()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);
        var requestId = await setup.Database
            .SqlQuery<Guid>($"""SELECT service_request_id AS "Value" FROM work_orders WHERE id = {workOrderId}""")
            .SingleAsync();

        // Before start: approved order with accepted request -> WO WaitingParts, SR stays Accepted.
        await using (var approveContext = database.CreateContext())
        {
            await approveContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE service_requests SET status = 'Accepted' WHERE id = {requestId};
                 UPDATE work_orders SET status = 'Approved' WHERE id = {workOrderId};
                 """);
            var approved = await CreateService(approveContext, Guid.NewGuid(), new ControllableInventoryClient())
                .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);
            Assert.Equal("Reserved", approved.Status);
        }

        await using (var beforeStart = database.CreateContext())
        {
            Assert.Equal(
                "WaitingParts",
                await beforeStart.Database.SqlQuery<string>(
                        $"""SELECT status AS "Value" FROM work_orders WHERE id = {workOrderId}""")
                    .SingleAsync());
            Assert.Equal(
                "Accepted",
                await beforeStart.Database.SqlQuery<string>(
                        $"""SELECT status AS "Value" FROM service_requests WHERE id = {requestId}""")
                    .SingleAsync());
        }

        // After start: in-progress order and request -> both WaitingParts once a new part is reserved.
        var secondPartId = Guid.NewGuid();
        await using (var startedSeed = database.CreateContext())
        {
            await startedSeed.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO parts (id, sku, name, unit, unit_price, is_active)
                 VALUES ({secondPartId}, {"RAM-" + secondPartId.ToString("N")[..8]}, 'RAM module', 'pcs', 100, true);

                 UPDATE service_requests SET status = 'InProgress' WHERE id = {requestId};
                 UPDATE work_orders SET status = 'InProgress', started_at = now() WHERE id = {workOrderId};
                 """);
        }

        await using (var startedContext = database.CreateContext())
        {
            var reserved = await CreateService(startedContext, Guid.NewGuid(), new ControllableInventoryClient())
                .ReservePartAsync(workOrderId, new ReservePartRequest(secondPartId, 1), CancellationToken.None);
            Assert.Equal("Reserved", reserved.Status);
        }

        await using (var afterStart = database.CreateContext())
        {
            Assert.Equal(
                "WaitingParts",
                await afterStart.Database.SqlQuery<string>(
                        $"""SELECT status AS "Value" FROM work_orders WHERE id = {workOrderId}""")
                    .SingleAsync());
            Assert.Equal(
                "WaitingParts",
                await afterStart.Database.SqlQuery<string>(
                        $"""SELECT status AS "Value" FROM service_requests WHERE id = {requestId}""")
                    .SingleAsync());
        }
    }

    [PostgresFact]
    public async Task Reserve_timeout_retries_same_request_id_and_reconciles_to_reserved()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var calls = 0;
        var inventory = new ControllableInventoryClient
        {
            ReserveHandler = (request, _) =>
            {
                var call = Interlocked.Increment(ref calls);
                if (call <= 3)
                {
                    return Task.FromResult(new InventoryReservationResult(
                        request.RequestId,
                        "timeout",
                        null,
                        Array.Empty<InventoryReservationItemResult>(),
                        "transport timeout"));
                }

                return Task.FromResult(new InventoryReservationResult(
                    request.RequestId,
                    "reserved",
                    "1c-res-recovered",
                    request.Items
                        .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity))
                        .ToArray(),
                    null));
            }
        };

        await using (var firstContext = database.CreateContext())
        {
            var first = await CreateService(firstContext, userId, inventory)
                .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);
            Assert.Equal("Timeout", first.Status);
            Assert.Equal(3, inventory.ReserveRequests.Count);
            Assert.All(inventory.ReserveRequests, request =>
            {
                Assert.Equal(inventory.ReserveRequests[0].RequestId, request.RequestId);
                Assert.NotNull(request.PayloadHash);
                Assert.Equal(workOrderId, request.WorkOrderId.GetValueOrDefault());
            });
        }

        await using (var secondContext = database.CreateContext())
        {
            var retried = await CreateService(secondContext, Guid.NewGuid(), inventory)
                .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);
            Assert.Equal("Reserved", retried.Status);
            Assert.Equal("1c-res-recovered", retried.ExternalReservationId);
            Assert.Equal(4, inventory.ReserveRequests.Count);
            Assert.Equal(inventory.ReserveRequests[0].RequestId, inventory.ReserveRequests[^1].RequestId);
        }
    }

    [PostgresFact]
    public async Task Reserve_network_exception_retries_same_request_id_and_reconciles_to_reserved()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var handler = new NetworkFailureReservationHandler();
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:8090")
        };
        var inventory = new OneCInventoryClient(httpClient);

        await using var context = database.CreateContext();
        var reservation = await CreateService(context, userId, inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);

        Assert.Equal("Reserved", reservation.Status);
        Assert.Equal("1c-res-after-network-failure", reservation.ExternalReservationId);
        Assert.Equal(3, handler.ReserveRequests.Count);
        Assert.All(handler.ReserveRequests, request =>
        {
            Assert.Equal(handler.ReserveRequests[0].RequestId, request.RequestId);
            Assert.Equal(handler.ReserveRequests[0].PayloadHash, request.PayloadHash);
            Assert.NotNull(request.PayloadHash);
        });
        Assert.Equal(
            "/api/v1/reservations/" + handler.ReserveRequests[0].RequestId,
            handler.ReconcilePath);
    }

    [PostgresFact]
    public async Task Reserve_http_503_after_reservation_persisted_retries_and_reconciles_to_reserved()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, partId, _, userId) = await SeedWorkOrderAsync(setup);

        var handler = new ServerErrorAfterPersistReservationHandler();
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:8090")
        };
        var inventory = new OneCInventoryClient(httpClient);

        await using var context = database.CreateContext();
        var reservation = await CreateService(context, userId, inventory)
            .ReservePartAsync(workOrderId, new ReservePartRequest(partId, 1), CancellationToken.None);

        Assert.Equal("Reserved", reservation.Status);
        Assert.Equal("1c-res-after-503", reservation.ExternalReservationId);
        Assert.Equal(1, handler.StoredReservations);
        Assert.Equal(3, handler.ReserveRequests.Count);
        Assert.All(handler.ReserveRequests, request =>
        {
            Assert.Equal(handler.ReserveRequests[0].RequestId, request.RequestId);
            Assert.Equal(handler.ReserveRequests[0].PayloadHash, request.PayloadHash);
            Assert.NotNull(request.PayloadHash);
        });
        Assert.Equal(
            "/api/v1/reservations/" + handler.ReserveRequests[0].RequestId,
            handler.ReconcilePath);
    }

    private static async Task<(Guid WorkOrderId, Guid PartId, decimal PartPrice, Guid UserId)> SeedWorkOrderAsync(
        ServiceFlowDbContext context)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var workOrderId = Guid.NewGuid();
        var partId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const decimal partPrice = 100m;
        var unique = workOrderId.ToString("N");
        var sku = "SSD-" + unique[..8].ToUpperInvariant();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"RS-" + unique[..8]}, 'Reservation Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {"rs-" + unique + "@test"}, {"RS-" + unique + "@TEST"}, {"rs-" + unique}, {"RS-" + unique}, false, false, false, true, 0, 'Reservation User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Reservation Customer', 'Owner', '+1', 'rs@test', 'Address', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'Reservation Asset', 'Acme', 'M1', {"SN-" + unique}, NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-" + unique[..10]}, {customerId}, {assetId}, {branchId}, 'Reservation saga request', 'Normal', 'Accepted', {userId}, NULL, now(), now(), NULL);

             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, cancel_reason, created_at, updated_at)
             VALUES ({workOrderId}, {"WO-" + unique[..10]}, {requestId}, NULL, '', 'Draft', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', NULL, now(), now());

             INSERT INTO parts (id, sku, name, unit, unit_price, is_active)
             VALUES ({partId}, {sku}, 'SSD 1TB', 'pcs', {partPrice}, true);
             """);

        return (workOrderId, partId, partPrice, userId);
    }

    private static async Task<Guid> SeedPartAsync(ServiceFlowDbContext context, string skuPrefix, decimal price)
    {
        var partId = Guid.NewGuid();
        var sku = skuPrefix + "-" + partId.ToString("N")[..6].ToUpperInvariant();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO parts (id, sku, name, unit, unit_price, is_active)
             VALUES ({partId}, {sku}, {"Part " + skuPrefix}, 'pcs', {price}, true)
             """);
        return partId;
    }

    private static async Task<int> CountReservationsAsync(
        DisposablePostgresDatabase database,
        Guid workOrderId)
    {
        await using var context = database.CreateContext();
        return await context.PartReservations.CountAsync(item => item.WorkOrderId == workOrderId);
    }

    private static OperationsService CreateService(
        ServiceFlowDbContext context,
        Guid userId,
        IInventoryClient inventory) =>
        new(
            new OperationsRepository(context),
            new EfTransactionRunner(context),
            new TestCurrentUser(userId),
            inventory);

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

    private sealed class ServerErrorAfterPersistReservationHandler : HttpMessageHandler
    {
        public List<RecordedReservationRequest> ReserveRequests { get; } = new();

        public string? ReconcilePath { get; private set; }

        public int StoredReservations { get; private set; }

        private string? _sku;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post &&
                request.RequestUri?.AbsolutePath == "/api/v1/reservations")
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                var recorded = new RecordedReservationRequest(
                    root.GetProperty("requestId").GetString()!,
                    root.TryGetProperty("payloadHash", out var payloadHash) ? payloadHash.GetString() : null,
                    root.GetProperty("items")[0].GetProperty("sku").GetString()!);
                lock (ReserveRequests)
                {
                    ReserveRequests.Add(recorded);
                    if (StoredReservations == 0)
                    {
                        StoredReservations = 1;
                        _sku = recorded.Sku;
                    }
                }

                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent(
                        "{\"error\":\"reservation saved, response failed\"}",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            if (request.Method == HttpMethod.Get &&
                request.RequestUri?.AbsolutePath.StartsWith("/api/v1/reservations/", StringComparison.Ordinal) == true)
            {
                ReconcilePath = request.RequestUri.AbsolutePath;
                var requestId = Uri.UnescapeDataString(request.RequestUri.Segments[^1]);
                var sku = _sku ?? ReserveRequests[0].Sku;
                var payload = new
                {
                    reservationId = "1c-res-after-503",
                    requestId,
                    status = "reserved",
                    items = new[] { new InventoryReservationItemResult(sku, 1, 1) }
                };
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                        Encoding.UTF8,
                        "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private sealed class NetworkFailureReservationHandler : HttpMessageHandler
    {
        public List<RecordedReservationRequest> ReserveRequests { get; } = new();

        public string? ReconcilePath { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post &&
                request.RequestUri?.AbsolutePath == "/api/v1/reservations")
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                var recorded = new RecordedReservationRequest(
                    root.GetProperty("requestId").GetString()!,
                    root.TryGetProperty("payloadHash", out var payloadHash) ? payloadHash.GetString() : null,
                    root.GetProperty("items")[0].GetProperty("sku").GetString()!);
                lock (ReserveRequests)
                {
                    ReserveRequests.Add(recorded);
                }

                throw new HttpRequestException("connection reset before response");
            }

            if (request.Method == HttpMethod.Get &&
                request.RequestUri?.AbsolutePath.StartsWith("/api/v1/reservations/", StringComparison.Ordinal) == true)
            {
                ReconcilePath = request.RequestUri.AbsolutePath;
                var requestId = Uri.UnescapeDataString(request.RequestUri.Segments[^1]);
                var sku = ReserveRequests[0].Sku;
                var payload = new
                {
                    reservationId = "1c-res-after-network-failure",
                    requestId,
                    status = "reserved",
                    items = new[] { new InventoryReservationItemResult(sku, 1, 1) }
                };
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                        Encoding.UTF8,
                        "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private sealed record RecordedReservationRequest(string RequestId, string? PayloadHash, string Sku);

    private sealed class ControllableInventoryClient : IInventoryClient
    {
        public List<InventoryReservationRequest> ReserveRequests { get; } = new();

        public List<string> ReleaseRequests { get; } = new();

        public Func<InventoryReservationRequest, CancellationToken, Task<InventoryReservationResult>>? ReserveHandler { get; set; }

        public Func<string, CancellationToken, Task>? ReleaseHandler { get; set; }

        public Task<InventoryReservationResult> ReserveAsync(
            InventoryReservationRequest request,
            CancellationToken cancellationToken)
        {
            int sequence;
            lock (ReserveRequests)
            {
                ReserveRequests.Add(request);
                sequence = ReserveRequests.Count;
            }

            if (ReserveHandler is { } handler)
            {
                return handler(request, cancellationToken);
            }

            return Task.FromResult(new InventoryReservationResult(
                request.RequestId,
                "reserved",
                $"1c-res-{sequence:0000}",
                request.Items
                    .Select(item => new InventoryReservationItemResult(item.Sku, item.Quantity))
                    .ToArray(),
                null));
        }

        public Task ReleaseAsync(string reservationId, CancellationToken cancellationToken)
        {
            lock (ReleaseRequests)
            {
                ReleaseRequests.Add(reservationId);
            }

            if (ReleaseHandler is { } handler)
            {
                return handler(reservationId, cancellationToken);
            }

            return Task.CompletedTask;
        }
    }
}
