using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Operations;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class TechnicianAuthorizationIntegrationTests
{
    [PostgresFact]
    public async Task Technician_can_act_only_on_assigned_work_order()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, assignedTechnicianId) = await SeedAsync(setup);

        await using var assignedContext = database.CreateContext();
        var assignedService = CreateService(
            assignedContext,
            new TestCurrentUser(assignedTechnicianId, "Technician"));
        var started = await assignedService.StartDiagnosisAsync(workOrderId, CancellationToken.None);
        Assert.Equal("Diagnosis", started.Status);

        await using var otherContext = database.CreateContext();
        var otherService = CreateService(
            otherContext,
            new TestCurrentUser(Guid.NewGuid(), "Technician"));
        var exception = await Assert.ThrowsAsync<ForbiddenOperationException>(() =>
            otherService.CompleteDiagnosisAsync(
                workOrderId,
                new DiagnosisRequest("Fault", 100m, 0m),
                CancellationToken.None));
        Assert.Contains("G15-X11", exception.Message, StringComparison.Ordinal);

        await using var elevatedContext = database.CreateContext();
        var adminService = CreateService(
            elevatedContext,
            new TestCurrentUser(Guid.NewGuid(), "Administrator"));
        var completed = await adminService.CompleteDiagnosisAsync(
            workOrderId,
            new DiagnosisRequest("Fault", 100m, 0m),
            CancellationToken.None);
        Assert.Equal("AwaitingApproval", completed.Status);
    }

    [PostgresFact]
    public async Task Unassigned_work_order_rejects_technician_actions()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();
        var (workOrderId, _) = await SeedAsync(setup, assignTechnician: false);

        await using var context = database.CreateContext();
        var service = CreateService(context, new TestCurrentUser(Guid.NewGuid(), "Technician"));

        await Assert.ThrowsAsync<ForbiddenOperationException>(() =>
            service.StartDiagnosisAsync(workOrderId, CancellationToken.None));
    }

    private static async Task<(Guid WorkOrderId, Guid TechnicianId)> SeedAsync(
        ServiceFlowDbContext context,
        bool assignTechnician = true)
    {
        var branchId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var workOrderId = Guid.NewGuid();
        var technicianId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var unique = workOrderId.ToString("N");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ({branchId}, {"TA-" + unique[..8]}, 'Tech Auth Branch', 'UTC', true, now());

             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, full_name, status, created_at, updated_at)
             VALUES ({userId}, {branchId}, {"ta-" + unique + "@test"}, {"TA-" + unique + "@TEST"}, {"ta-" + unique}, {"TA-" + unique}, false, false, false, true, 0, 'Tech Auth User', 'ACTIVE', now(), now()),
                    ({technicianId}, {branchId}, {"ta-tech-" + unique + "@test"}, {"TA-TECH-" + unique + "@TEST"}, {"ta-tech-" + unique}, {"TA-TECH-" + unique}, false, false, false, true, 0, 'Assigned Technician', 'ACTIVE', now(), now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ({customerId}, {branchId}, 'Tech Auth Customer', 'Owner', '+1', 'ta@test', 'Address', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ({assetId}, {customerId}, NULL, 'Tech Auth Asset', 'Acme', 'M1', {"SN-" + unique}, NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ({requestId}, {"SR-" + unique[..10]}, {customerId}, {assetId}, {branchId}, 'Tech auth request', 'Normal', 'Accepted', {userId}, NULL, now(), now(), NULL);

             INSERT INTO work_orders (id, number, service_request_id, technician_id, technician_name, status, scheduled_at, started_at, completed_at, diagnosis, repair_result, warranty_days, labor_cost, parts_cost, estimate_decision, cancel_reason, created_at, updated_at)
             VALUES ({workOrderId}, {"WO-" + unique[..10]}, {requestId}, {(assignTechnician ? technicianId : (Guid?)null)}, {(assignTechnician ? "Assigned Technician" : string.Empty)}, 'Draft', NULL, NULL, NULL, '', '', 0, 0, 0, 'Pending', NULL, now(), now());
             """);

        return (workOrderId, technicianId);
    }

    private static OperationsService CreateService(ServiceFlowDbContext context, ICurrentUser currentUser) =>
        new(
            new OperationsRepository(context),
            new EfTransactionRunner(context),
            currentUser,
            new ThrowingInventoryClient());

    private sealed class TestCurrentUser : ICurrentUser
    {
        public TestCurrentUser(Guid userId, params string[] roles)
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
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ReleaseAsync(string reservationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
