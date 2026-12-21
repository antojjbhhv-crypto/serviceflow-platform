using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class DiagnosticProtocolIntegrationTests
{
    [PostgresFact]
    public async Task Diagnostic_protocol_add_finalize_guards_and_completion_gate()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "DG-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "DiagModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-DG-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Diag request " + tag, "dg-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "dg-order-" + tag);

        // Diagnostics require the work order in Diagnosis
        using (var early = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "SSD", conclusion = "Too early" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        }

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");

        // Completion is blocked without a final diagnostic and pending estimate
        using (var noProtocol = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/complete"))
        {
            Assert.Equal(HttpStatusCode.Conflict, noProtocol.StatusCode);
        }

        Guid firstId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "SSD", conclusion = "Bad sectors", complexity = "Medium", estimatedHours = 1.5m }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            firstId = document.RootElement.GetProperty("id").GetGuid();
            Assert.False(document.RootElement.GetProperty("isFinal").GetBoolean());
            Assert.Equal("SSD", document.RootElement.GetProperty("faultCategory").GetString());
            Assert.Equal("Bad sectors", document.RootElement.GetProperty("conclusion").GetString());
            Assert.Equal(1.5m, document.RootElement.GetProperty("estimatedHours").GetDecimal());
        }

        // Second draft protocol is allowed (only one final is allowed)
        Guid secondId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "FAN", conclusion = "Noisy fan" }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            secondId = document.RootElement.GetProperty("id").GetGuid();
        }

        // Finalize requires content when the draft lacks it
        using (var finalizeEmpty = await PostAsync(harness.Admin, $"/api/v1/diagnostics/{secondId}/finalize", new { }))
        {
            // second draft already has content; finalized below. First finalize an empty draft instead.
            Assert.Equal(HttpStatusCode.OK, finalizeEmpty.StatusCode);
        }

        // A second final diagnostic is rejected (DG-02)
        using (var duplicateFinal = await PostAsync(harness.Admin, $"/api/v1/diagnostics/{firstId}/finalize", new { }))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicateFinal.StatusCode);
        }

        // Final diagnostic is read-only: re-finalize is a conflict
        using (var refinalize = await PostAsync(harness.Admin, $"/api/v1/diagnostics/{secondId}/finalize", new { }))
        {
            Assert.Equal(HttpStatusCode.Conflict, refinalize.StatusCode);
        }

        // New draft after a final exists is rejected
        using (var afterFinal = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "CPU", conclusion = "Late" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, afterFinal.StatusCode);
        }

        // Completion still requires a pending estimate
        using (var noEstimate = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/complete"))
        {
            Assert.Equal(HttpStatusCode.Conflict, noEstimate.StatusCode);
        }

        // Draft estimate is not enough: it must be submitted
        Guid estimateId;
        using (var draft = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, draft.StatusCode);
            using var document = JsonDocument.Parse(await draft.Content.ReadAsStringAsync());
            estimateId = document.RootElement.GetProperty("id").GetGuid();
        }

        await PostAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/items",
            new { kind = "Labor", description = "Diagnostics", quantity = 1m, unitPrice = 100m });

        using (var draftNotSubmitted = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/complete"))
        {
            Assert.Equal(HttpStatusCode.Conflict, draftNotSubmitted.StatusCode);
        }

        await PostAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/submit");

        // Still Diagnosis: no estimate-derived costs are invented before approval
        using (var completed = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/complete"))
        {
            Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
            using var document = JsonDocument.Parse(await completed.Content.ReadAsStringAsync());
            Assert.Equal("AwaitingApproval", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(0m, document.RootElement.GetProperty("totalCost").GetDecimal());
            Assert.Equal("Noisy fan", document.RootElement.GetProperty("diagnosis").GetString());
        }

        Assert.Equal("AwaitingApproval", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal("WaitingCustomer", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{requestId}'"));

        // GET list/detail and audit/outbox
        using (var list = await harness.Admin.GetAsync($"/api/v1/work-orders/{workOrderId}/diagnostics"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            var items = document.RootElement.EnumerateArray().ToList();
            Assert.Equal(2, items.Count);
            Assert.Single(items, item => item.GetProperty("isFinal").GetBoolean());
        }

        using (var detail = await harness.Admin.GetAsync($"/api/v1/diagnostics/{secondId}"))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }

        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'Diagnostic' AND entity_id = '{secondId}' AND action = 'diagnostic.finalized')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'DiagnosticFinalized' AND payload->>'diagnosticId' = '{secondId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'DiagnosisCompleted' AND payload->>'workOrderId' = '{workOrderId}')"));

        // DB partial unique: only one final protocol per work order
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => harness.ExecuteSqlAsync(
            $"""
             INSERT INTO diagnostics (id, work_order_id, author_id, fault_category, conclusion, complexity, estimated_hours, is_final, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', '{technicianId}', 'X', 'Y', '', NULL, true, now())
             """));

        // Final diagnostic cannot be updated through the API
        using (var edit = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/diagnostics/{secondId}/finalize",
                   JsonSerializer.Serialize(new { faultCategory = "Other", conclusion = "Changed" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        }

        // Unassigned technician cannot add or finalize
        var otherTechName = "dgtech-" + tag;
        await harness.CreateUserAsync(otherTechName, "Technician");
        using var otherTech = await harness.SignInAsync(otherTechName);
        using (var foreignAdd = await PostAsync(otherTech, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "X", conclusion = "Y" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreignAdd.StatusCode);
        }

        using (var foreignFinalize = await PostAsync(otherTech, $"/api/v1/diagnostics/{firstId}/finalize", new { }))
        {
            // G15-X11 is checked before the DG-02 conflict for an unassigned technician.
            Assert.Equal(HttpStatusCode.Forbidden, foreignFinalize.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Finalize_requires_conclusion_when_draft_has_none()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "DG2-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "DiagModel2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-DG2-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Diag2 request " + tag, "dg2-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "dg2-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");

        Guid diagnosticId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnostics",
                   new { faultCategory = "", conclusion = " " }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            diagnosticId = document.RootElement.GetProperty("id").GetGuid();
            Assert.False(document.RootElement.GetProperty("isFinal").GetBoolean());
        }

        using (var finalizeEmpty = await PostAsync(harness.Admin, $"/api/v1/diagnostics/{diagnosticId}/finalize", new { }))
        {
            Assert.Equal(HttpStatusCode.Conflict, finalizeEmpty.StatusCode);
        }

        Assert.False(await ScalarBoolAsync(
            harness.ConnectionString, $"SELECT is_final FROM diagnostics WHERE id = '{diagnosticId}'"));

        using (var finalize = await PostAsync(harness.Admin, $"/api/v1/diagnostics/{diagnosticId}/finalize",
                   new { faultCategory = "SSD", conclusion = "Controller failure" }))
        {
            Assert.Equal(HttpStatusCode.OK, finalize.StatusCode);
            using var document = JsonDocument.Parse(await finalize.Content.ReadAsStringAsync());
            Assert.True(document.RootElement.GetProperty("isFinal").GetBoolean());
            Assert.Equal("Controller failure", document.RootElement.GetProperty("conclusion").GetString());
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
        using var response = await PostAsync(harness.Admin, path, body);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> PostAsync(G5HttpSession session, string path, object? body = null) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));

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
             VALUES ('{customerId}', '{harness.BranchId}', 'Diag Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'Diag Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'Diag Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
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
             VALUES ('{technicianId}', '{harness.BranchId}', 'dgtech-{unique}@test', 'DGTECH-{unique}@TEST',
                     'dgtech-{unique}', 'DGTECH-{unique}', false, false, false, true, 0, 'Diag Tech {tag}', 'ACTIVE', now(), now());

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

    private static async Task<bool> ScalarBoolAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<Guid> ScalarGuidAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync() is Guid value ? value : Guid.Empty;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
