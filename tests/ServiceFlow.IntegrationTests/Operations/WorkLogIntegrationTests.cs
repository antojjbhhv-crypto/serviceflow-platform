using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class WorkLogIntegrationTests
{
    [PostgresFact]
    public async Task Work_log_open_close_calculates_minutes_and_enforces_guards()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "WL-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "WorkLogModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-WL-" + tag);

        var technicianName = "wltech-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);
        var otherTechName = "wlother-" + tag;
        await harness.CreateUserAsync(otherTechName, "Technician");
        using var otherTech = await harness.SignInAsync(otherTechName);
        var warehouseName = "wlwh-" + tag;
        await harness.CreateUserAsync(warehouseName, "WarehouseManager");
        using var warehouse = await harness.SignInAsync(warehouseName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "WorkLog request " + tag, "wl-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "wl-order-" + tag);

        // Draft order: work log cannot be started yet
        using (var tooEarly = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });

        // Scheduled (not InProgress): still not allowed
        using (var scheduledOnly = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, scheduledOnly.StatusCode);
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);

        // Other technician and WarehouseManager are rejected by EnsureTechnicianMayActOn
        using (var foreign = await PostAsync(otherTech, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        }

        using (var warehouseStart = await PostAsync(warehouse, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, warehouseStart.StatusCode);
        }

        // Assigned technician opens the record
        Guid workLogId;
        using (var started = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/start",
                   new { comment = "Diagnostics" }))
        {
            Assert.Equal(HttpStatusCode.Created, started.StatusCode);
            using var document = JsonDocument.Parse(await started.Content.ReadAsStringAsync());
            workLogId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(workOrderId, document.RootElement.GetProperty("workOrderId").GetGuid());
            Assert.Equal(technicianId, document.RootElement.GetProperty("technicianId").GetGuid());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("endedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("minutes").ValueKind);
            Assert.Equal("Diagnostics", document.RootElement.GetProperty("comment").GetString());
        }

        // Second open record for the same technician and order is rejected
        using (var secondOpen = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, secondOpen.StatusCode);
        }

        // Stop requires the assigned technician
        using (var foreignStop = await PostAsync(otherTech, $"/api/v1/work-orders/{workOrderId}/work-logs/stop"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreignStop.StatusCode);
        }

        // Backdate started_at so the elapsed time is deterministic, then stop
        await harness.ExecuteSqlAsync(
            $"UPDATE work_logs SET started_at = '{DateTimeOffset.UtcNow.AddMinutes(-125).AddSeconds(-30):O}' WHERE id = '{workLogId}'");
        using (var stopped = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/stop"))
        {
            Assert.Equal(HttpStatusCode.OK, stopped.StatusCode);
            using var document = JsonDocument.Parse(await stopped.Content.ReadAsStringAsync());
            Assert.NotEqual(JsonValueKind.Null, document.RootElement.GetProperty("endedAt").ValueKind);
            var minutes = document.RootElement.GetProperty("minutes").GetInt32();
            Assert.InRange(minutes, 125, 126);
        }

        Assert.Equal(await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT minutes FROM work_logs WHERE id = '{workLogId}'"),
            await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT floor(extract(epoch FROM (ended_at - started_at)) / 60)::int FROM work_logs WHERE id = '{workLogId}'"));

        // No open record: stop returns 404
        using (var noOpen = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/stop"))
        {
            Assert.Equal(HttpStatusCode.NotFound, noOpen.StatusCode);
        }

        // Database CHECK rejects a manual minutes value that does not match the interval
        var sqlState = await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO work_logs (id, work_order_id, technician_id, started_at, ended_at, minutes, comment)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', '{technicianId}', now() - interval '10 minutes', now() - interval '5 minutes', 42, '')
             """);
        Assert.Equal("23514", sqlState);

        var openSqlState = await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO work_logs (id, work_order_id, technician_id, started_at, ended_at, minutes, comment)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', '{technicianId}', now(), now() - interval '1 minute', 1, '')
             """);
        Assert.Equal("23514", openSqlState);

        // List and detail are readable by staff, other technician sees the record too (no per-technician visibility rule in S5.2)
        using (var list = await technician.GetAsync($"/api/v1/work-orders/{workOrderId}/work-logs"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.Equal(1, document.RootElement.GetArrayLength());
        }

        using (var detail = await otherTech.GetAsync($"/api/v1/work-logs/{workLogId}"))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }

        // Reopen the log in Rework after a failed quality check
        await PostExpectedAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete", HttpStatusCode.OK,
            new { repairResult = "Replaced", warrantyDays = 30 });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/quality/fail", HttpStatusCode.OK,
            new { reason = "Quality rework" });
        using (var reworkStart = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/start"))
        {
            Assert.Equal(HttpStatusCode.Created, reworkStart.StatusCode);
        }

        using (var reworkStop = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/work-logs/stop"))
        {
            Assert.Equal(HttpStatusCode.OK, reworkStop.StatusCode);
        }

        // Audit and outbox
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'WorkLog' AND entity_id = '{workLogId}' AND action = 'worklog.stopped')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'WorkLogStarted' AND payload->>'workOrderId' = '{workOrderId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'WorkLogStopped' AND payload->>'workOrderId' = '{workOrderId}')"));
    }

    [PostgresFact]
    public async Task Concurrent_start_of_work_log_for_one_technician_leaves_one_open_record()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "WL2-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "WorkLogModel2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-WL2-" + tag);
        var technicianName = "wltech2-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "WorkLog race " + tag, "wl2-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "wl2-order-" + tag);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);

        using var sessionA = await harness.SignInAsync(technicianName);
        using var sessionB = await harness.SignInAsync(technicianName);
        var responses = await Task.WhenAll(
            PostAsync(sessionA, $"/api/v1/work-orders/{workOrderId}/work-logs/start"),
            PostAsync(sessionB, $"/api/v1/work-orders/{workOrderId}/work-logs/start"));
        var codes = responses.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 201, 409 }, codes);
        Assert.Equal(1, await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT count(*)::int FROM work_logs WHERE work_order_id = '{workOrderId}' AND ended_at IS NULL"));
    }

    private static async Task<string> CaptureSqlStateAsync(G5HttpHarness harness, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return string.Empty;
        }
        catch (Npgsql.PostgresException exception)
        {
            return exception.SqlState;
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

    private static async Task PostExpectedAsync(
        G5HttpSession session,
        string path,
        HttpStatusCode expected,
        object? body = null)
    {
        using var response = await PostAsync(session, path, body);
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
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

    private static async Task<int> ScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'WorkLog Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'WorkLog Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'WorkLog Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
