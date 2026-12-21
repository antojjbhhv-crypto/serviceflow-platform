using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class ReworkReasonIntegrationTests
{
    [PostgresFact]
    public async Task Quality_fail_requires_rework_reason_and_records_it()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RW-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "ReworkModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RW-" + tag);
        var technicianId = await harness.CreateUserAsync("rwtech-" + tag, "Technician");
        var dispatcherName = "rwdisp-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        using var technician = await harness.SignInAsync("rwtech-" + tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Rework request " + tag, "rw-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rw-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimate/approve");
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/appointments",
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/schedule/appointment",
            new { scheduledAt = appointmentAt });
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/complete",
            new { repairResult = "Replaced", warrantyDays = 30 });

        // 1. Fail without a reason is rejected (400 REWORK_REASON_REQUIRED); order stays in QualityCheck
        using (var missingBody = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/fail", null))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missingBody.StatusCode);
            Assert.Contains("REWORK_REASON_REQUIRED", await missingBody.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using (var blank = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/fail", new { reason = "   " }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        }

        using (var tooLong = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/fail", new { reason = new string('r', 1001) }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        }

        Assert.Equal("QualityCheck", await WorkOrderStatusAsync(harness, workOrderId));
        Assert.Equal("", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT rework_reason FROM work_orders WHERE id = '{workOrderId}'"));

        // 2. Technician cannot fail quality (role Dispatcher/Administrator per owner decision 2026-12-17)
        using (var techFail = await PostSessionRawAsync(technician, $"/api/v1/work-orders/{workOrderId}/quality/fail", new { reason = "Rework" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, techFail.StatusCode);
        }

        // 3. Fail with a reason: REWORK, reason saved; DTO exposes it
        using (var failed = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/fail",
                   new { reason = "  Board still flickers  " }))
        {
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
            using var document = JsonDocument.Parse(await failed.Content.ReadAsStringAsync());
            Assert.Equal("Rework", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Board still flickers", document.RootElement.GetProperty("reworkReason").GetString());
        }

        Assert.Equal("Board still flickers", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT rework_reason FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'WorkOrder' AND entity_id = '{workOrderId}' AND action = 'workorder.quality.rework' AND details LIKE '%Board still flickers%')"));

        // 4. Repeating the command outside QualityCheck is a conflict and keeps the reason
        using (var failAgain = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/fail", new { reason = "Second" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, failAgain.StatusCode);
        }

        Assert.Equal("Board still flickers", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT rework_reason FROM work_orders WHERE id = '{workOrderId}'"));

        // 5. Database CHECK rejects a Rework order with an empty reason; an empty reason is allowed outside Rework
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"UPDATE work_orders SET status = 'Rework', rework_reason = '' WHERE id = '{workOrderId}'"));
        Assert.Equal(string.Empty, await CaptureSqlStateAsync(harness,
            $"UPDATE work_orders SET status = 'Cancelled' WHERE FALSE"));

        // 6. REWORK -> IN_PROGRESS via /start keeps the reason and allows a new quality cycle
        await PostSessionAsync(technician, $"/api/v1/work-orders/{workOrderId}/start");
        await PostSessionAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete",
            new { repairResult = "Board replaced again", warrantyDays = 30 });
        using (var passed = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/quality/pass", null))
        {
            Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
            using var document = JsonDocument.Parse(await passed.Content.ReadAsStringAsync());
            Assert.Equal("Completed", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal("Board still flickers", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT rework_reason FROM work_orders WHERE id = '{workOrderId}'"));

        // 7. Delivered keeps the reason too
        using (var delivered = await PostSessionRawAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/deliver", null))
        {
            Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
            using var document = JsonDocument.Parse(await delivered.Content.ReadAsStringAsync());
            Assert.Equal("Delivered", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Board still flickers", document.RootElement.GetProperty("reworkReason").GetString());
        }
    }

    private static Task PostAsync(G5HttpHarness harness, string path, object? body = null) =>
        PostSessionAsync(harness.Admin, path, body);

    private static Task<HttpResponseMessage> PostSessionRawAsync(G5HttpSession session, string path, object? body) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));

    private static async Task PostSessionAsync(G5HttpSession session, string path, object? body = null)
    {
        using var response = await PostSessionRawAsync(session, path, body);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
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

    private static async Task<string> WorkOrderStatusAsync(G5HttpHarness harness, Guid workOrderId) =>
        await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM work_orders WHERE id = '{workOrderId}'");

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

    private static async Task<bool> ExistsAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToString(await command.ExecuteScalarAsync() ?? string.Empty) ?? string.Empty;
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'RW Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"INSERT INTO equipment_categories (id, parent_id, code, name, is_active) VALUES ('{categoryId}', NULL, '{code}', 'RW Category', true)");
        return categoryId;
    }

    private static async Task<Guid> InsertModelAsync(G5HttpHarness harness, Guid categoryId, string modelName)
    {
        var modelId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications, is_active) VALUES ('{modelId}', '{categoryId}', 'Acme', '{modelName}', NULL, true)");
        return modelId;
    }

    private static async Task<Guid> InsertAssetAsync(G5HttpHarness harness, Guid customerId, Guid modelId, string serialNumber)
    {
        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'RW Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
