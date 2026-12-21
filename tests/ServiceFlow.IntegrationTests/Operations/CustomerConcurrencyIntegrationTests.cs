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

public sealed class CustomerConcurrencyIntegrationTests
{
    [PostgresFact]
    public async Task Create_request_and_deactivate_customer_are_serialized_on_customer_lock()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (_, customerId, assetId, userId) = await SeedAsync(context1, "ACTIVE", "ACTIVE");

        await using var transaction = await context1.Database.BeginTransactionAsync();
        var creator = CreateService(context1, userId);
        var created = await creator.CreateServiceRequestAsync(
            new CreateServiceRequestRequest(customerId, assetId, "Concurrent request", ServicePriority.Normal),
            CancellationToken.None);
        Assert.Equal(customerId, created.CustomerId);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var context2 = database.CreateContext();
        var deactivatorPid = await GetBackendPidAsync(context2);
        var deactivator = CreateService(context2, userId);
        var deactivateTask = deactivator.DeactivateCustomerAsync(customerId, "Concurrent deactivate", CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, deactivatorPid, blockerPid);
        Assert.False(deactivateTask.IsCompleted);

        await transaction.CommitAsync();

        var deactivated = await deactivateTask;
        Assert.Equal("INACTIVE", deactivated.Status);

        await using var context3 = database.CreateContext();
        var rejected = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(context3, userId).CreateServiceRequestAsync(
                new CreateServiceRequestRequest(customerId, assetId, "After deactivate", ServicePriority.Normal),
                CancellationToken.None));
        Assert.Contains("Inactive customer", rejected.Message, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Reactivate_and_archive_are_serialized_and_never_leave_active_archived_customer()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (_, customerId, _, userId) = await SeedAsync(context1, "INACTIVE", "RETIRED");

        await using (var transaction = await context1.Database.BeginTransactionAsync())
        {
            await context1.Database
                .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM customers WHERE id = {customerId} FOR UPDATE")
                .SingleAsync();
            var blockerPid = await GetBackendPidAsync(context1);

            await using var contextArchive = database.CreateContext();
            await using var contextReactivate = database.CreateContext();
            var archivePid = await GetBackendPidAsync(contextArchive);
            var reactivatePid = await GetBackendPidAsync(contextReactivate);
            var archiveTask = CreateService(contextArchive, userId)
                .ArchiveCustomerAsync(customerId, "Archive race", CancellationToken.None);
            var reactivateTask = CreateService(contextReactivate, userId)
                .ReactivateCustomerAsync(customerId, "Reactivate race", CancellationToken.None);

            await WaitUntilBlockedByAsync(database.ConnectionString, archivePid, blockerPid);
            await WaitUntilBlockedByAsync(database.ConnectionString, reactivatePid, blockerPid);
            Assert.False(archiveTask.IsCompleted);
            Assert.False(reactivateTask.IsCompleted);

            await transaction.RollbackAsync();

            var archiveException = await CaptureAsync(archiveTask);
            var reactivateException = await CaptureAsync(reactivateTask);

            Assert.True((archiveException is null) ^ (reactivateException is null));
            Assert.True(archiveException is null or InvalidOperationException);
            Assert.True(reactivateException is null or InvalidOperationException);

            await using var verification = database.CreateContext();
            var state = await verification.Database
                .SqlQuery<string>(
                    $"""
                     SELECT status || ':' || CASE WHEN archived_at IS NULL THEN 'open' ELSE 'archived' END AS "Value"
                     FROM customers WHERE id = {customerId}
                     """)
                .SingleAsync();

            Assert.True(state is "INACTIVE:archived" or "ACTIVE:open", state);
        }
    }

    [PostgresFact]
    public async Task Archive_customer_waits_for_asset_row_lock_before_checking_assets()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (_, customerId, assetId, userId) = await SeedAsync(context1, "INACTIVE", "ACTIVE");

        await using (var transaction = await context1.Database.BeginTransactionAsync())
        {
            await context1.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE assets SET status = 'RETIRED' WHERE id = {assetId}");
            var blockerPid = await GetBackendPidAsync(context1);

            await using var contextArchive = database.CreateContext();
            var archivePid = await GetBackendPidAsync(contextArchive);
            var archiveTask = CreateService(contextArchive, userId)
                .ArchiveCustomerAsync(customerId, "Archive after retirement", CancellationToken.None);

            await WaitUntilBlockedByAsync(database.ConnectionString, archivePid, blockerPid);
            Assert.False(archiveTask.IsCompleted);

            await transaction.CommitAsync();

            var archived = await archiveTask;
            Assert.Equal("INACTIVE", archived.Status);
            Assert.NotNull(archived.ArchivedAt);
        }

        await using var verification = database.CreateContext();
        var state = await verification.Database
            .SqlQuery<string>(
                $"""
                 SELECT (customers.archived_at IS NOT NULL)::text || ':' || assets.status AS "Value"
                 FROM customers
                 JOIN assets ON assets.customer_id = customers.id
                 WHERE customers.id = {customerId}
                 """)
            .SingleAsync();
        Assert.Equal("true:RETIRED", state);
    }

    [PostgresFact]
    public async Task Update_customer_waits_for_customer_lock_and_fails_after_archive_commits()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextArchive = database.CreateContext();
        await contextArchive.Database.MigrateAsync();
        var (_, customerId, _, userId) = await SeedAsync(contextArchive, "INACTIVE", "RETIRED");

        await using var archiveTransaction = await contextArchive.Database.BeginTransactionAsync();
        var archived = await CreateService(contextArchive, userId)
            .ArchiveCustomerAsync(customerId, "Archive wins", CancellationToken.None);
        Assert.Equal("INACTIVE", archived.Status);
        Assert.NotNull(archived.ArchivedAt);
        var archivePid = await GetBackendPidAsync(contextArchive);

        await using var contextUpdate = database.CreateContext();
        var updatePid = await GetBackendPidAsync(contextUpdate);
        var updateTask = CreateService(contextUpdate, userId).UpdateCustomerAsync(
            customerId,
            new UpdateCustomerRequest("Changed Name", "Changed Owner", "+2", "changed@test", "Changed address"),
            CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, updatePid, archivePid);
        Assert.False(updateTask.IsCompleted);

        await archiveTransaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => updateTask);
        Assert.Contains("Archived customer is immutable", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        var storedName = await verification.Database
            .SqlQuery<string>($"SELECT name AS \"Value\" FROM customers WHERE id = {customerId}")
            .SingleAsync();
        Assert.Equal("Concurrency Customer", storedName);
    }

    [PostgresFact]
    public async Task Set_primary_contact_waits_for_customer_lock_and_fails_after_archive_commits()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextArchive = database.CreateContext();
        await contextArchive.Database.MigrateAsync();
        var (_, customerId, _, userId) = await SeedAsync(contextArchive, "INACTIVE", "RETIRED");
        var contactId = await SeedContactAsync(contextArchive, customerId, "Primary Candidate", false);

        await using var archiveTransaction = await contextArchive.Database.BeginTransactionAsync();
        var archived = await CreateService(contextArchive, userId)
            .ArchiveCustomerAsync(customerId, "Archive wins", CancellationToken.None);
        Assert.NotNull(archived.ArchivedAt);
        var archivePid = await GetBackendPidAsync(contextArchive);

        await using var contextContacts = database.CreateContext();
        var contactsPid = await GetBackendPidAsync(contextContacts);
        var setPrimaryTask = CreateService(contextContacts, userId)
            .SetPrimaryContactAsync(customerId, contactId, CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, contactsPid, archivePid);
        Assert.False(setPrimaryTask.IsCompleted);

        await archiveTransaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => setPrimaryTask);
        Assert.Contains("Archived customer is immutable", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        var contact = await verification.CustomerContacts.AsNoTracking().SingleAsync(item => item.Id == contactId);
        Assert.False(contact.IsPrimary);
        Assert.Equal("ACTIVE", contact.Status);
    }

    [PostgresFact]
    public async Task Deactivate_contact_waits_for_customer_lock_and_fails_after_archive_commits()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextArchive = database.CreateContext();
        await contextArchive.Database.MigrateAsync();
        var (_, customerId, _, userId) = await SeedAsync(contextArchive, "INACTIVE", "RETIRED");
        var contactId = await SeedContactAsync(contextArchive, customerId, "Active Contact", true);

        await using var archiveTransaction = await contextArchive.Database.BeginTransactionAsync();
        var archived = await CreateService(contextArchive, userId)
            .ArchiveCustomerAsync(customerId, "Archive wins", CancellationToken.None);
        Assert.NotNull(archived.ArchivedAt);
        var archivePid = await GetBackendPidAsync(contextArchive);

        await using var contextContacts = database.CreateContext();
        var contactsPid = await GetBackendPidAsync(contextContacts);
        var deactivateContactTask = CreateService(contextContacts, userId)
            .DeactivateContactAsync(customerId, contactId, CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, contactsPid, archivePid);
        Assert.False(deactivateContactTask.IsCompleted);

        await archiveTransaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => deactivateContactTask);
        Assert.Contains("Archived customer is immutable", exception.Message, StringComparison.Ordinal);

        await using var verification = database.CreateContext();
        var contact = await verification.CustomerContacts.AsNoTracking().SingleAsync(item => item.Id == contactId);
        Assert.True(contact.IsPrimary);
        Assert.Equal("ACTIVE", contact.Status);
    }

    [PostgresFact]
    public async Task Create_work_order_composite_waits_for_customer_lock_and_accepts_inactive_customer_after_deactivation()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextDeactivate = database.CreateContext();
        await contextDeactivate.Database.MigrateAsync();
        var (branchId, customerId, assetId, userId) = await SeedAsync(contextDeactivate, "ACTIVE", "ACTIVE");
        var technicianId = await SeedTechnicianAsync(contextDeactivate, branchId, "Concurrent Technician");
        var serviceRequestId = Guid.NewGuid();
        await contextDeactivate.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({serviceRequestId}, {"WO-RACE-" + serviceRequestId.ToString("N")[..8]}, {customerId}, {assetId}, {branchId}, 'Race request', 'Normal', 'Triaged', {userId}, NULL, now(), now(), NULL)
             """);

        await using var deactivateTransaction = await contextDeactivate.Database.BeginTransactionAsync();
        var deactivated = await CreateService(contextDeactivate, userId)
            .DeactivateCustomerAsync(customerId, "Concurrent deactivation", CancellationToken.None);
        Assert.Equal("INACTIVE", deactivated.Status);
        var deactivatePid = await GetBackendPidAsync(contextDeactivate);

        await using var contextWorkOrder = database.CreateContext();
        var workOrderPid = await GetBackendPidAsync(contextWorkOrder);
        var workOrderTask = CreateService(contextWorkOrder, userId)
            .CreateWorkOrderAsync(new CreateWorkOrderRequest(serviceRequestId, technicianId), CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, workOrderPid, deactivatePid);
        Assert.False(workOrderTask.IsCompleted);

        await deactivateTransaction.CommitAsync();

        var created = await workOrderTask;
        Assert.Equal("Draft", created.Status);
        Assert.Equal(technicianId, created.TechnicianId);

        await using var verification = database.CreateContext();
        var stored = await verification.Database
            .SqlQuery<string>(
                $"""
                 SELECT (service_requests.status || ':' || work_orders.status || ':' || COALESCE(work_orders.technician_id::text, '')) AS "Value"
                 FROM service_requests
                 JOIN work_orders ON work_orders.service_request_id = service_requests.id
                 WHERE service_requests.id = {serviceRequestId}
                 """)
            .SingleAsync();
        Assert.Equal($"Accepted:Draft:{technicianId}", stored);
    }

    [PostgresFact]
    public async Task Concurrent_composite_work_order_creation_creates_exactly_one_active_order()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context1 = database.CreateContext();
        await context1.Database.MigrateAsync();
        var (branchId, customerId, assetId, userId) = await SeedAsync(context1, "ACTIVE", "ACTIVE");
        var technicianId = await SeedTechnicianAsync(context1, branchId, "Race Technician");
        var requestId = Guid.NewGuid();
        await context1.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"WO-RACE2-" + requestId.ToString("N")[..8]}, {customerId}, {assetId}, {branchId}, 'Composite race request', 'Normal', 'Triaged', {userId}, NULL, now(), now(), NULL)
             """);

        await using var transaction = await context1.Database.BeginTransactionAsync();
        var first = await CreateService(context1, userId)
            .CreateWorkOrderAsync(new CreateWorkOrderRequest(requestId, technicianId), CancellationToken.None);
        Assert.Equal("Draft", first.Status);
        Assert.Equal(technicianId, first.TechnicianId);
        var blockerPid = await GetBackendPidAsync(context1);

        await using var context2 = database.CreateContext();
        var secondPid = await GetBackendPidAsync(context2);
        var secondTask = CreateService(context2, userId)
            .CreateWorkOrderAsync(new CreateWorkOrderRequest(requestId, technicianId), CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, secondPid, blockerPid);
        Assert.False(secondTask.IsCompleted);

        await transaction.CommitAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => secondTask);
        Assert.Contains("triaged", exception.Message, StringComparison.OrdinalIgnoreCase);

        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.WorkOrders.CountAsync(order => order.ServiceRequestId == requestId));
        Assert.Equal(
            "Accepted",
            await verification.Database
                .SqlQuery<string>($"SELECT status AS \"Value\" FROM service_requests WHERE id = {requestId}")
                .SingleAsync());
    }

    [PostgresFact]
    public async Task Triage_request_waits_for_service_request_row_lock_and_uses_committed_state()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextBlocker = database.CreateContext();
        await contextBlocker.Database.MigrateAsync();
        var (branchId, customerId, assetId, userId) = await SeedAsync(contextBlocker, "ACTIVE", "ACTIVE");
        var requestId = Guid.NewGuid();
        await contextBlocker.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-LOCK-" + requestId.ToString("N")[..8]}, {customerId}, {assetId}, {branchId}, 'Lock test', 'Normal', 'New', {userId}, NULL, now(), now(), NULL)
             """);

        await using var transaction = await contextBlocker.Database.BeginTransactionAsync();
        await contextBlocker.Database.SqlQuery<int>(
            $"""SELECT 1 AS "Value" FROM service_requests WHERE id = {requestId} FOR UPDATE""")
            .SingleAsync();
        var blockerPid = await GetBackendPidAsync(contextBlocker);

        await using var contextTriage = database.CreateContext();
        var triagePid = await GetBackendPidAsync(contextTriage);
        var triageTask = CreateService(contextTriage, userId)
            .TriageServiceRequestAsync(requestId, CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, triagePid, blockerPid);
        Assert.False(triageTask.IsCompleted);

        await transaction.CommitAsync();

        var triaged = await triageTask;
        Assert.Equal("Triaged", triaged.Status);

        await using var verification = database.CreateContext();
        var storedStatus = await verification.Database
            .SqlQuery<string>($"""SELECT status AS "Value" FROM service_requests WHERE id = {requestId}""")
            .SingleAsync();
        Assert.Equal("Triaged", storedStatus);
    }

    [PostgresFact]
    public async Task Start_diagnosis_waits_for_work_order_row_lock_and_commits_after_lock_release()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var contextBlocker = database.CreateContext();
        await contextBlocker.Database.MigrateAsync();
        var (branchId, customerId, assetId, userId) = await SeedAsync(contextBlocker, "ACTIVE", "ACTIVE");
        var requestId = Guid.NewGuid();
        var workOrderId = Guid.NewGuid();
        await contextBlocker.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-WO-LOCK-" + requestId.ToString("N")[..8]}, {customerId}, {assetId}, {branchId}, 'Work order lock test', 'Normal', 'Accepted', {userId}, {userId}, now(), now(), NULL);
             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, cancel_reason, created_at, updated_at)
             VALUES ({workOrderId}, {"WO-LOCK-" + workOrderId.ToString("N")[..8]}, {requestId}, NULL, '', 'Draft', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', NULL, now(), now());
             """);

        await using var transaction = await contextBlocker.Database.BeginTransactionAsync();
        await contextBlocker.Database.SqlQuery<int>(
            $"""SELECT 1 AS "Value" FROM work_orders WHERE id = {workOrderId} FOR UPDATE""")
            .SingleAsync();
        var blockerPid = await GetBackendPidAsync(contextBlocker);

        await using var contextTechnician = database.CreateContext();
        var technicianPid = await GetBackendPidAsync(contextTechnician);
        var startTask = CreateService(contextTechnician, userId)
            .StartDiagnosisAsync(workOrderId, CancellationToken.None);

        await WaitUntilBlockedByAsync(database.ConnectionString, technicianPid, blockerPid);
        Assert.False(startTask.IsCompleted);

        await transaction.CommitAsync();

        var started = await startTask;
        Assert.Equal("Diagnosis", started.Status);

        await using var verification = database.CreateContext();
        var storedStatus = await verification.Database
            .SqlQuery<string>($"""SELECT status AS "Value" FROM work_orders WHERE id = {workOrderId}""")
            .SingleAsync();
        Assert.Equal("Diagnosis", storedStatus);
    }

    private static async Task<(Guid BranchId, Guid CustomerId, Guid AssetId, Guid UserId)> SeedAsync(
        ServiceFlowDbContext context,
        string customerStatus,
        string assetStatus)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var branchCode = "CC-" + branchId.ToString("N")[..8];
        var email = "cc-" + userId.ToString("N") + "@test";
        var serialNumber = "SN-" + assetId.ToString("N");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {branchCode}, 'Concurrency Branch', 'UTC', true, now());

             INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {email}, {email}, {email}, {email}, false, false, false, true, 0, 'Concurrency User', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Concurrency Customer', 'Owner', '+1', 'cc@test', 'Address', {customerStatus}, now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'Concurrency Asset', 'Acme', 'M1', {serialNumber}, NULL, NULL, 'HQ', '', {assetStatus}, now());
             """);

        return (branchId, customerId, assetId, userId);
    }

    private static async Task<Guid> SeedContactAsync(
        ServiceFlowDbContext context,
        Guid customerId,
        string fullName,
        bool isPrimary)
    {
        var contactId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, status, created_at)
             VALUES ({contactId}, {customerId}, {fullName}, 'contact@test', '+1', 'Head', {isPrimary}, 'ACTIVE', now())
             """);
        return contactId;
    }

    private static async Task<Guid> SeedTechnicianAsync(
        ServiceFlowDbContext context,
        Guid branchId,
        string fullName)
    {
        var technicianId = Guid.NewGuid();
        var roleId = await context.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM roles WHERE code = 'TECHNICIAN' LIMIT 1""")
            .FirstOrDefaultAsync();

        if (roleId == Guid.Empty)
        {
            roleId = Guid.NewGuid();
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp)
                 VALUES ({roleId}, 'TECHNICIAN', 'Technician', 'TECHNICIAN', {Guid.NewGuid().ToString()})
                 """);
        }

        var unique = technicianId.ToString("N");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({technicianId}, {branchId}, {"tech-" + unique + "@test"}, {"TECH-" + unique + "@TEST"},
                     {"tech-" + unique}, {"TECH-" + unique}, false, false, false, true, 0, {fullName}, 'ACTIVE', now(), now());

             INSERT INTO user_roles (user_id, role_id) VALUES ({technicianId}, {roleId});

             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ({technicianId}, {branchId}, NULL, now());
             """);

        return technicianId;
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

    private static async Task<Exception?> CaptureAsync(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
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
