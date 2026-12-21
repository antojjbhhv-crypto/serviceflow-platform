using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class WorkOrderLifecycleSyncIntegrationTests
{
    [PostgresFact]
    public async Task Work_order_lifecycle_keeps_service_request_status_pair_in_sync()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S4-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-S4-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-S4-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Lifecycle " + tag, "s4-req-" + tag);
        Assert.Equal("Triaged", await RequestStatusAsync(harness, requestId));

        Guid workOrderId;
        using (var order = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/work-orders",
                   JsonSerializer.Serialize(new { serviceRequestId = requestId, technicianId }),
                   "s4-order-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, order.StatusCode);
            using var document = JsonDocument.Parse(await order.Content.ReadAsStringAsync());
            workOrderId = document.RootElement.GetProperty("id").GetGuid();
        }

        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Draft", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Diagnosis", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Faulty board", laborCost = 100m, partsCost = 0m });
        Assert.Equal("WaitingCustomer", await RequestStatusAsync(harness, requestId));
        Assert.Equal("AwaitingApproval", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimate/approve");
        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Approved", await WorkOrderStatusAsync(harness, workOrderId));

        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/appointments",
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/schedule/appointment",
            new { scheduledAt = appointmentAt });
        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Scheduled", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/start");
        Assert.Equal("InProgress", await RequestStatusAsync(harness, requestId));
        Assert.Equal("InProgress", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/complete",
            new { repairResult = "Board replaced", warrantyDays = 90 });
        Assert.Equal("InProgress", await RequestStatusAsync(harness, requestId));
        Assert.Equal("QualityCheck", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/quality/fail",
            new { reason = "Board not fixed" });
        Assert.Equal("InProgress", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Rework", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/start");
        Assert.Equal("InProgress", await RequestStatusAsync(harness, requestId));
        Assert.Equal("InProgress", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/complete",
            new { repairResult = "Board replaced after rework", warrantyDays = 90 });
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/quality/pass");
        Assert.Equal("Resolved", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Completed", await WorkOrderStatusAsync(harness, workOrderId));

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/deliver");
        Assert.Equal("Resolved", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Delivered", await WorkOrderStatusAsync(harness, workOrderId));

        using (var response = await PostReasonAsync(harness, $"/api/v1/requests/{requestId}/close", "History fixed"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal("Closed", await RequestStatusAsync(harness, requestId));

        var synced = await ScalarStringAsync(
            harness.ConnectionString,
            $"SELECT count(*)::text FROM audit_logs WHERE action = 'request.status_synced' AND entity_id = '{requestId}'");
        Assert.True(int.Parse(synced) >= 4, $"Expected at least 4 synchronized transitions, got {synced}");

        _ = modelId;
    }

    [PostgresFact]
    public async Task Cancellation_before_start_is_dispatcher_allowed_and_after_start_requires_manager()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S4-CCAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-CC-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-CC-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        // Case 1: cancel before start (Draft) -> request returns to Triaged.
        var beforeRequestId = await CreateRequestAsync(harness, customerId, assetId, "Cancel before start " + tag, "s4-cancel-before-" + tag);
        var beforeOrderId = await CreateWorkOrderAsync(harness, beforeRequestId, technicianId, "s4-order-before-" + tag);
        Assert.Equal("Accepted", await RequestStatusAsync(harness, beforeRequestId));

        using (var cancel = await PostCancellationAsync(
                   harness.Admin,
                   $"/api/v1/work-orders/{beforeOrderId}/cancel",
                   new { reason = "Customer changed mind", initiator = "SERVICE_CENTER", reasonCode = "OTHER" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        Assert.Equal("Cancelled", await WorkOrderStatusAsync(harness, beforeOrderId));
        Assert.Equal("Triaged", await RequestStatusAsync(harness, beforeRequestId));

        // A new work order can be created for the returned request, with the next WO number.
        var secondOrderId = await CreateWorkOrderAsync(harness, beforeRequestId, technicianId, "s4-order-second-" + tag);
        Assert.Equal("Accepted", await RequestStatusAsync(harness, beforeRequestId));

        // Case 2: cancel after start -> request returns to Triaged (G2 initiator split still open).
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/diagnosis",
            new { diagnosis = "Fault", laborCost = 10m, partsCost = 0m });
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/estimate/approve");
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/appointments",
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/schedule/appointment",
            new { scheduledAt = appointmentAt });
        await PostAsync(harness, $"/api/v1/work-orders/{secondOrderId}/start");
        Assert.Equal("InProgress", await RequestStatusAsync(harness, beforeRequestId));

        using (var denied = await PostCancellationAsync(
                   harness.Admin,
                   $"/api/v1/work-orders/{secondOrderId}/cancel",
                   new { reason = "Stopped after start", initiator = "SERVICE_CENTER", reasonCode = "NOT_REPAIRABLE" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        var managerName = "s7-manager-" + tag;
        var managerId = await harness.CreateUserAsync(managerName, "Manager");
        using var manager = await harness.SignInAsync(managerName);
        using (var cancel = await PostCancellationAsync(
                   manager,
                   $"/api/v1/work-orders/{secondOrderId}/cancel",
                   new { reason = "Stopped after start", initiator = "SERVICE_CENTER", reasonCode = "NOT_REPAIRABLE" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        Assert.Equal("Cancelled", await WorkOrderStatusAsync(harness, secondOrderId));
        Assert.Equal("Triaged", await RequestStatusAsync(harness, beforeRequestId));
        Assert.Equal("SERVICE_CENTER", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT cancel_initiator FROM work_orders WHERE id = '{secondOrderId}'"));
        Assert.Equal("NOT_REPAIRABLE", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT cancel_reason_code FROM work_orders WHERE id = '{secondOrderId}'"));
        Assert.Equal(managerId, await ScalarGuidAsync(
            harness.ConnectionString, $"SELECT cancelled_by FROM work_orders WHERE id = '{secondOrderId}'"));
        Assert.True(await ExistsAsync(
            harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_id = '{secondOrderId}' AND action = 'workorder.cancel.manager_confirmed' AND user_id = '{managerId}')"));
    }

    [PostgresFact]
    public async Task Completed_work_order_cancellation_requires_manager_even_without_started_at()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S7-COMP-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "S7-Comp-Model-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-S7-COMP-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);
        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Completed cancel " + tag, "s7-completed-" + tag);
        var orderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "s7-completed-order-" + tag);

        await using (var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using (var requestCommand = new Npgsql.NpgsqlCommand(
                             "UPDATE service_requests SET status='Resolved' WHERE id=@request", connection))
            {
                requestCommand.Parameters.AddWithValue("request", requestId);
                await requestCommand.ExecuteNonQueryAsync();
            }

            await using (var orderCommand = new Npgsql.NpgsqlCommand(
                             "UPDATE work_orders SET status='Completed', started_at=NULL, completed_at=now() WHERE id=@order", connection))
            {
                orderCommand.Parameters.AddWithValue("order", orderId);
                await orderCommand.ExecuteNonQueryAsync();
            }
        }

        using (var denied = await PostCancellationAsync(
                   harness.Admin,
                   $"/api/v1/work-orders/{orderId}/cancel",
                   new { reason = "Cancel completed before delivery", initiator = "SERVICE_CENTER", reasonCode = "OTHER" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        var managerName = "s7-completed-manager-" + tag;
        var managerId = await harness.CreateUserAsync(managerName, "Manager");
        using var manager = await harness.SignInAsync(managerName);
        using (var cancel = await PostCancellationAsync(
                   manager,
                   $"/api/v1/work-orders/{orderId}/cancel",
                   new { reason = "Cancel completed before delivery", initiator = "SERVICE_CENTER", reasonCode = "OTHER" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        Assert.Equal("Cancelled", await WorkOrderStatusAsync(harness, orderId));
        Assert.Equal("Closed", await RequestStatusAsync(harness, requestId));
        Assert.Equal(managerId, await ScalarGuidAsync(
            harness.ConnectionString, $"SELECT cancelled_by FROM work_orders WHERE id = '{orderId}'"));
        _ = modelId;
    }

    [PostgresFact]
    public async Task Customer_initiated_cancellation_closes_request_and_persists_reason_code()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S7-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "S7-Model-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-S7-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);
        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Customer cancel " + tag, "s7-customer-" + tag);
        var orderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "s7-order-" + tag);

        using (var systemCancel = await PostCancellationAsync(
                   harness.Admin,
                   $"/api/v1/work-orders/{orderId}/cancel",
                   new { reason = "System initiated", initiator = "SYSTEM", reasonCode = "OTHER" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, systemCancel.StatusCode);
        }

        using (var cancel = await PostCancellationAsync(
                   harness.Admin,
                   $"/api/v1/work-orders/{orderId}/cancel",
                   new { reason = "Customer declined repair", initiator = "CUSTOMER", reasonCode = "CUSTOMER_DECLINED" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        Assert.Equal("Cancelled", await WorkOrderStatusAsync(harness, orderId));
        Assert.Equal("Closed", await RequestStatusAsync(harness, requestId));
        Assert.Equal("CUSTOMER", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT cancel_initiator FROM work_orders WHERE id = '{orderId}'"));
        Assert.Equal("CUSTOMER_DECLINED", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT cancel_reason_code FROM work_orders WHERE id = '{orderId}'"));
        Assert.Equal("Customer declined repair", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT cancel_reason FROM work_orders WHERE id = '{orderId}'"));
        Assert.Equal(harness.AdminUserId, await ScalarGuidAsync(
            harness.ConnectionString, $"SELECT cancelled_by FROM work_orders WHERE id = '{orderId}'"));
        Assert.True(await ExistsAsync(
            harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM work_orders WHERE id = '{orderId}' AND cancelled_at IS NOT NULL)"));
        Assert.Equal("Customer declined repair", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT closed_reason FROM service_requests WHERE id = '{requestId}'"));
        Assert.Equal("workorder.cancelled", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT action FROM audit_logs WHERE entity_id = '{orderId}' AND action = 'workorder.cancelled' ORDER BY created_at DESC LIMIT 1"));

        _ = modelId;
    }

    [PostgresFact]
    public async Task Estimate_rejection_closes_the_request_and_blocks_duplicate_work_order_rules()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S4-RCAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-RC-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RC-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Refuse estimate " + tag, "s4-refuse-" + tag);
        var orderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "s4-order-refuse-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{orderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{orderId}/diagnosis",
            new { diagnosis = "Expensive fault", laborCost = 1000m, partsCost = 0m });
        Assert.Equal("WaitingCustomer", await RequestStatusAsync(harness, requestId));

        await PostAsync(harness, $"/api/v1/work-orders/{orderId}/estimate/reject");
        Assert.Equal("Rejected", await WorkOrderStatusAsync(harness, orderId));
        Assert.Equal("Closed", await RequestStatusAsync(harness, requestId));
        Assert.Equal(
            "Repair refused by the customer.",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT closed_reason FROM service_requests WHERE id = '{requestId}'"));

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{requestId}/triage", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, triage.StatusCode);
        }
    }

    private static async Task<Guid> CreateRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId,
        string description,
        string key)
    {
        Guid requestId;
        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   JsonSerializer.Serialize(new { customerId, assetId, description, priority = "Normal" }),
                   key)))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            requestId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{requestId}/triage", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
        }

        return requestId;
    }

    private static async Task<Guid> CreateWorkOrderAsync(
        G5HttpHarness harness,
        Guid requestId,
        Guid technicianId,
        string key)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/work-orders",
            JsonSerializer.Serialize(new { serviceRequestId = requestId, technicianId }),
            key));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task PostAsync(G5HttpHarness harness, string path, object? body = null)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static Task<HttpResponseMessage> PostReasonAsync(G5HttpHarness harness, string path, string reason) =>
        harness.Admin.SendAsync(G5HttpSession.CreatePost(
            path,
            JsonSerializer.Serialize(new { reason }),
            key: null));

    private static Task<HttpResponseMessage> PostCancellationAsync(G5HttpSession session, string path, object body) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            JsonSerializer.Serialize(body),
            key: null));

    private static Task<string> RequestStatusAsync(G5HttpHarness harness, Guid requestId) =>
        ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{requestId}'");

    private static Task<string> WorkOrderStatusAsync(G5HttpHarness harness, Guid workOrderId) =>
        ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM work_orders WHERE id = '{workOrderId}'");

    private static async Task<bool> ExistsAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'S4 Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'S4 Category', true)
             """);
        return categoryId;
    }

    private static async Task<Guid> InsertModelAsync(G5HttpHarness harness, Guid categoryId, string modelName)
    {
        var modelId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications, is_active)
             VALUES ('{modelId}', '{categoryId}', 'Acme', '{modelName}', NULL, true)
             """);
        return modelId;
    }

    private static async Task<Guid> InsertAssetAsync(G5HttpHarness harness, Guid customerId, Guid modelId, string serialNumber)
    {
        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'S4 Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static async Task<Guid> SeedTechnicianAsync(G5HttpHarness harness, string tag)
    {
        var technicianId = Guid.NewGuid();
        var roleId = await ScalarGuidAsync(harness.ConnectionString, "SELECT id FROM roles WHERE code = 'TECHNICIAN' LIMIT 1");
        if (roleId == Guid.Empty)
        {
            roleId = Guid.NewGuid();
            await harness.ExecuteSqlAsync(
                $"""
                 INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp)
                 VALUES ('{roleId}', 'TECHNICIAN', 'Technician', 'TECHNICIAN', '{Guid.NewGuid()}')
                 """);
        }

        var unique = technicianId.ToString("N");
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                access_failed_count, full_name, status, created_at, updated_at)
             VALUES ('{technicianId}', '{harness.BranchId}', 's4tech-{unique}@test', 'S4TECH-{unique}@TEST',
                     's4tech-{unique}', 'S4TECH-{unique}', false, false, false, true, 0, 'S4 Tech {tag}', 'ACTIVE', now(), now());

             INSERT INTO user_roles (user_id, role_id) VALUES ('{technicianId}', '{roleId}');

             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ('{technicianId}', '{harness.BranchId}', NULL, now());
             """);
        return technicianId;
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static async Task<Guid> ScalarGuidAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (Guid)(await command.ExecuteScalarAsync() ?? Guid.Empty);
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
