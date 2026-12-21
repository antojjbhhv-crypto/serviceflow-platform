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

public sealed class RepairTaskConcurrencyIntegrationTests
{
    [PostgresFact]
    public async Task Add_waits_for_order_completion_and_rejects_open_task_when_order_reaches_quality_check()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var seed = await SeedInProgressOrderAsync(context1, withTask: false);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        // Hold the WorkOrder root lock (the row is read FOR UPDATE inside the transaction).
        await context1.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM work_orders WHERE id = {seed.WorkOrderId} FOR UPDATE");
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextAdd = database.CreateContext();
        var addPid = await GetBackendPidAsync(contextAdd);
        var addTask = CreateService(contextAdd, seed.TechnicianId, "Technician").AddRepairTaskAsync(
            seed.WorkOrderId,
            new AddRepairTaskRequest("Concurrent task", 1m),
            null,
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, addPid, blockerPid);
        Assert.False(addTask.IsCompleted);

        await transaction.CommitAsync();
        var added = await addTask;
        Assert.Equal("PLANNED", added.Status);

        // The order now has a PLANNED task: moving to QUALITY_CHECK must be rejected.
        await using var contextComplete = database.CreateContext();
        var completeTask = CreateService(contextComplete, seed.TechnicianId, "Technician")
            .CompleteWorkOrderAsync(seed.WorkOrderId, new CompleteWorkOrderRequest("Done", 30), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => completeTask);
        Assert.Contains("PLANNED or IN_PROGRESS repair tasks", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        Assert.Equal(WorkOrderStatus.InProgress, await verification.WorkOrders.Select(order => order.Status).SingleAsync());
        Assert.Equal(1, await verification.RepairTasks.CountAsync(task => task.WorkOrderId == seed.WorkOrderId));
        Assert.Equal(RepairTaskStatus.Planned, await verification.RepairTasks.Select(task => task.Status).SingleAsync());
    }

    [PostgresFact]
    public async Task Complete_waits_for_add_task_and_rejects_quality_check_after_task_committed()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var seed = await SeedInProgressOrderAsync(context1, withTask: false);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        _ = await CreateService(context1, seed.TechnicianId, "Technician")
            .CompleteWorkOrderAsync(seed.WorkOrderId, new CompleteWorkOrderRequest("Done", 30), CancellationToken.None);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextAdd = database.CreateContext();
        var addPid = await GetBackendPidAsync(contextAdd);
        var addTask = CreateService(contextAdd, seed.TechnicianId, "Technician").AddRepairTaskAsync(
            seed.WorkOrderId,
            new AddRepairTaskRequest("Task after complete", 1m),
            null,
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, addPid, blockerPid);
        Assert.False(addTask.IsCompleted);

        await transaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => addTask);
        Assert.Contains("QualityCheck", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        Assert.Equal(WorkOrderStatus.QualityCheck, await verification.WorkOrders.Select(order => order.Status).SingleAsync());
        Assert.Equal(0, await verification.RepairTasks.CountAsync(task => task.WorkOrderId == seed.WorkOrderId));
    }

    [PostgresFact]
    public async Task Add_waits_for_cancel_and_rejects_when_order_is_cancelled()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var seed = await SeedInProgressOrderAsync(context1, withTask: false);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        _ = await CreateService(context1, seed.AdminId, "Manager").CancelWorkOrderAsync(
            seed.WorkOrderId,
            new CancelWorkOrderRequest("Concurrent cancel", "SERVICE_CENTER", "OTHER"),
            CancellationToken.None);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextAdd = database.CreateContext();
        var addPid = await GetBackendPidAsync(contextAdd);
        var addTask = CreateService(contextAdd, seed.TechnicianId, "Technician").AddRepairTaskAsync(
            seed.WorkOrderId,
            new AddRepairTaskRequest("Task after cancel", 1m),
            null,
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, addPid, blockerPid);
        Assert.False(addTask.IsCompleted);

        await transaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => addTask);
        Assert.Contains("Cancelled", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        Assert.Equal(WorkOrderStatus.Cancelled, await verification.WorkOrders.Select(order => order.Status).SingleAsync());
        Assert.Equal(0, await verification.RepairTasks.CountAsync(task => task.WorkOrderId == seed.WorkOrderId));
    }

    [PostgresFact]
    public async Task Cancel_waits_for_add_and_cancels_in_progress_task_after_commit()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var seed = await SeedInProgressOrderAsync(context1, withTask: true);

        // Start the prepared task in its own committed transaction so it is IN_PROGRESS
        await using (var starter = database.CreateContext())
        {
            var started = await CreateService(starter, seed.TechnicianId, "Technician")
                .StartRepairTaskAsync(seed.FirstTaskId, CancellationToken.None);
            Assert.Equal("IN_PROGRESS", started.Status);
        }

        await using var transaction = await context1.Database.BeginTransactionAsync();
        var taskService = CreateService(context1, seed.TechnicianId, "Technician");
        // Add a second task and keep the transaction open: the cancel must wait for the WorkOrder root lock
        _ = await taskService.AddRepairTaskAsync(
            seed.WorkOrderId,
            new AddRepairTaskRequest("Second task", 1m),
            null,
            CancellationToken.None);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var contextCancel = database.CreateContext();
        var cancelPid = await GetBackendPidAsync(contextCancel);
        var cancelTask = CreateService(contextCancel, seed.AdminId, "Manager").CancelWorkOrderAsync(
            seed.WorkOrderId,
            new CancelWorkOrderRequest("Cancel after commit", "SERVICE_CENTER", "OTHER"),
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, cancelPid, blockerPid);
        Assert.False(cancelTask.IsCompleted);

        await transaction.CommitAsync();
        var cancelled = await cancelTask;
        Assert.Equal("Cancelled", cancelled.Status);

        await using var verification = database.CreateContext();
        var tasks = await verification.RepairTasks.Where(task => task.WorkOrderId == seed.WorkOrderId).ToListAsync();
        Assert.Equal(2, tasks.Count);
        Assert.All(tasks, task => Assert.Equal(RepairTaskStatus.Cancelled, task.Status));
        var systemAudits = await verification.AuditLogs
            .Where(log => log.EntityType == "RepairTask" && log.Action == "repairtask.cancelled")
            .ToListAsync();
        Assert.Equal(2, systemAudits.Count(log => log.UserId == SystemActor.UserId && log.Details!.Contains("WORK_ORDER_CANCELLED")));
    }

    private static async Task<(Guid CustomerId, Guid AssetId, Guid WorkOrderId, Guid TechnicianId, Guid AdminId, Guid FirstTaskId)> SeedInProgressOrderAsync(
        ServiceFlowDbContext context,
        bool withTask)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var technicianId = Guid.NewGuid();
        var serviceRequestId = Guid.NewGuid();
        var workOrderId = Guid.NewGuid();
        var firstTaskId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"S53-" + branchId.ToString("N")[..8]}, 'S53 Concurrency Branch', 'UTC', true, now());

             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({adminId}, {branchId}, {"s53-admin-" + adminId.ToString("N") + "@test"}, {"S53-ADMIN-" + adminId.ToString("N") + "@TEST"}, {adminId.ToString("N")}, {adminId.ToString("N").ToUpperInvariant()}, false, false, false, true, 0, 'S53 Admin', 'ACTIVE', now(), now()),
                    ({technicianId}, {branchId}, {"s53-tech-" + technicianId.ToString("N") + "@test"}, {"S53-TECH-" + technicianId.ToString("N") + "@TEST"}, {technicianId.ToString("N")}, {technicianId.ToString("N").ToUpperInvariant()}, false, false, false, true, 0, 'S53 Tech', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'S53 Customer', 'Owner', '+1', 's53@test', 'Address', 'company', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'S53 Asset', 'Acme', 'M1', {"SN-S53-" + assetId.ToString("N")}, NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at, closed_reason, reopened_reason)
             VALUES ({serviceRequestId}, {"SR-S53-" + serviceRequestId.ToString("N")[..8]}, {customerId}, {assetId}, {branchId}, 'S53 request', 'Normal', 'InProgress', {adminId}, now(), now(), '', '');

             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, created_at, updated_at, started_at)
             VALUES ({workOrderId}, {"WO-S53-" + workOrderId.ToString("N")[..8]}, {serviceRequestId}, {technicianId}, 'S53 Tech', 'InProgress', 'Fault', '', 0, 0, 0, 'Approved', now(), now(), now());
             """);

        if (withTask)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at)
                 VALUES ({firstTaskId}, {workOrderId}, 'Prepared task', 1, NULL, 'PLANNED', now());
                 """);
        }

        return (customerId, assetId, workOrderId, technicianId, adminId, withTask ? firstTaskId : Guid.Empty);
    }

    private static OperationsService CreateService(ServiceFlowDbContext context, Guid userId, string role) =>
        new(
            new OperationsRepository(context),
            new EfTransactionRunner(context),
            new TestCurrentUser(userId, role),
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
        public TestCurrentUser(Guid userId, string role)
        {
            UserId = userId;
            Roles = new[] { role };
        }

        public Guid? UserId { get; }

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles { get; }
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
