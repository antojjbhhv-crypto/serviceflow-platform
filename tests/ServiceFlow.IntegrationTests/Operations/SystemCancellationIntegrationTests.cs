using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Operations;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class SystemCancellationIntegrationTests
{
    [PostgresFact]
    public async Task System_actor_cancels_pre_start_order_with_persisted_metadata_and_returns_request_to_triage()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var seeded = await SeedAsync(setup);

        await using var context = database.CreateContext();
        var service = CreateService(context, new SystemCurrentUser());
        var cancelled = await service.CancelWorkOrderBySystemAsync(
            seeded.WorkOrderId,
            new SystemCancelWorkOrderRequest("Automatic cancellation: parts are unavailable.", "PARTS_UNAVAILABLE"),
            CancellationToken.None);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal("SYSTEM", cancelled.CancelInitiator);
        Assert.Equal("PARTS_UNAVAILABLE", cancelled.CancelReasonCode);
        Assert.Equal("Automatic cancellation: parts are unavailable.", cancelled.CancelReason);
        Assert.Equal(SystemActor.UserId, cancelled.CancelledBy);
        Assert.NotNull(cancelled.CancelledAt);

        await using var verification = database.CreateContext();
        var storedOrder = await verification.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == seeded.WorkOrderId);
        Assert.Equal(WorkOrderStatus.Cancelled, storedOrder.Status);
        Assert.Equal("SYSTEM", storedOrder.CancelInitiator);
        Assert.Equal("PARTS_UNAVAILABLE", storedOrder.CancelReasonCode);
        Assert.Equal(SystemActor.UserId, storedOrder.CancelledBy);

        var requestStatus = await verification.ServiceRequests.AsNoTracking()
            .Where(item => item.Id == seeded.RequestId)
            .Select(item => item.Status)
            .SingleAsync();
        Assert.Equal(ServiceRequestStatus.Triaged, requestStatus);

        Assert.True(await verification.AuditLogs.AnyAsync(log =>
            log.Action == "workorder.cancelled" &&
            log.EntityId == seeded.WorkOrderId &&
            log.Details.Contains("initiator=SYSTEM") &&
            log.Details.Contains("cancelledBy=" + SystemActor.UserId)));
        var outboxMatches = await verification.Database
            .SqlQueryRaw<bool>(
                """
                SELECT EXISTS (
                    SELECT 1 FROM outbox_events
                    WHERE type = 'WorkOrderCancelled'
                      AND payload->>'initiator' = 'SYSTEM'
                      AND payload->>'reasonCode' = 'PARTS_UNAVAILABLE') AS "Value"
                """)
            .SingleAsync();
        Assert.True(outboxMatches);

        var systemUser = await verification.Users.AsNoTracking().SingleAsync(user => user.Id == SystemActor.UserId);
        Assert.Null(systemUser.PasswordHash);
        Assert.Null(systemUser.BranchId);
        Assert.False(await verification.UserRoles.AnyAsync(item => item.UserId == SystemActor.UserId));
    }

    [PostgresFact]
    public async Task System_cancellation_is_limited_to_the_system_actor_and_pre_start_orders()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var seeded = await SeedAsync(setup);

        // A human administrator cannot invoke the SYSTEM entry point.
        await using (var humanContext = database.CreateContext())
        {
            var humanService = CreateService(humanContext, new RoleCurrentUser(Guid.NewGuid(), "Administrator"));
            await Assert.ThrowsAsync<ForbiddenOperationException>(() =>
                humanService.CancelWorkOrderBySystemAsync(
                    seeded.WorkOrderId,
                    new SystemCancelWorkOrderRequest("Not allowed", "OTHER"),
                    CancellationToken.None));
        }

        // The SYSTEM initiator stays rejected through the public human API method.
        await using (var systemContext = database.CreateContext())
        {
            var systemService = CreateService(systemContext, new SystemCurrentUser());
            await Assert.ThrowsAsync<ForbiddenOperationException>(() =>
                systemService.CancelWorkOrderAsync(
                    seeded.WorkOrderId,
                    new CancelWorkOrderRequest("Human API must not accept SYSTEM", "SYSTEM", "OTHER"),
                    CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                systemService.CancelWorkOrderBySystemAsync(
                    seeded.WorkOrderId,
                    new SystemCancelWorkOrderRequest("Customer declined is not a system reason", "CUSTOMER_DECLINED"),
                    CancellationToken.None));
        }

        await using (var unchanged = database.CreateContext())
        {
            var order = await unchanged.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == seeded.WorkOrderId);
            Assert.Equal(WorkOrderStatus.Draft, order.Status);
            Assert.Null(order.CancelInitiator);
            Assert.Null(order.CancelledBy);
        }

        // After repair start the SYSTEM entry point must refuse and leave the order untouched.
        await using (var startSeed = database.CreateContext())
        {
            await startSeed.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE work_orders SET status = 'InProgress', started_at = now() WHERE id = {seeded.WorkOrderId};
                 UPDATE service_requests SET status = 'InProgress' WHERE id = {seeded.RequestId};
                 """);
        }

        await using (var startedContext = database.CreateContext())
        {
            var service = CreateService(startedContext, new SystemCurrentUser());
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.CancelWorkOrderBySystemAsync(
                    seeded.WorkOrderId,
                    new SystemCancelWorkOrderRequest("Too late for system cancellation", "OTHER"),
                    CancellationToken.None));
            Assert.Contains("before the repair has started", exception.Message, StringComparison.Ordinal);
        }

        await using (var finalCheck = database.CreateContext())
        {
            var order = await finalCheck.WorkOrders.AsNoTracking().SingleAsync(item => item.Id == seeded.WorkOrderId);
            Assert.Equal(WorkOrderStatus.InProgress, order.Status);
            Assert.Null(order.CancelInitiator);
            var requestStatus = await finalCheck.ServiceRequests.AsNoTracking()
                .Where(item => item.Id == seeded.RequestId)
                .Select(item => item.Status)
                .SingleAsync();
            Assert.Equal(ServiceRequestStatus.InProgress, requestStatus);
        }
    }

    private static async Task<(Guid WorkOrderId, Guid RequestId)> SeedAsync(ServiceFlowDbContext context)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var workOrderId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var unique = workOrderId.ToString("N");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"SC-" + unique[..8]}, 'System Cancel Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {"sc-" + unique + "@test"}, {"SC-" + unique + "@TEST"}, {"sc-" + unique}, {"SC-" + unique}, false, false, false, true, 0, 'System Cancel User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'System Cancel Customer', 'Owner', '+1', 'sc@test', 'Address', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'System Cancel Asset', 'Acme', 'M1', {"SN-" + unique}, NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-" + unique[..10]}, {customerId}, {assetId}, {branchId}, 'System cancel request', 'Normal', 'Accepted', {userId}, NULL, now(), now(), NULL);

             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, created_at, updated_at)
             VALUES ({workOrderId}, {"WO-" + unique[..10]}, {requestId}, NULL, '', 'Draft', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', now(), now());
             """);

        return (workOrderId, requestId);
    }

    private static OperationsService CreateService(ServiceFlowDbContext context, ICurrentUser currentUser) =>
        new(
            new OperationsRepository(context),
            new EfTransactionRunner(context),
            currentUser,
            new ThrowingInventoryClient());

    private sealed class SystemCurrentUser : ICurrentUser
    {
        public Guid? UserId => SystemActor.UserId;

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles { get; } = Array.Empty<string>();
    }

    private sealed class RoleCurrentUser : ICurrentUser
    {
        public RoleCurrentUser(Guid userId, params string[] roles)
        {
            UserId = userId;
            Roles = roles;
        }

        public Guid? UserId { get; }

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles { get; }
    }

    private sealed class ThrowingInventoryClient : IInventoryClient
    {
        public Task<InventoryReservationResult> ReserveAsync(
            InventoryReservationRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ReleaseAsync(string reservationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
