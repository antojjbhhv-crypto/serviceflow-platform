using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class NotificationIntegrationTests
{
    [PostgresFact]
    public async Task Estimate_events_create_in_system_notifications_with_recipient_only_read()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "NT-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "NotifModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-NT-" + tag);

        var technicianName = "nttech-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);

        var customerName = "ntcust-" + tag;
        var customerUserId = await harness.CreateUserAsync(customerName, "Customer");
        await harness.ExecuteSqlAsync(
            $"INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES ('{customerId}', '{customerUserId}', NULL, now())");
        using var customer = await harness.SignInAsync(customerName);

        var otherName = "ntother-" + tag;
        await harness.CreateUserAsync(otherName, "Customer");
        using var other = await harness.SignInAsync(otherName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Notif request " + tag, "nt-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "nt-order-" + tag);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            HttpStatusCode.OK, new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });

        Guid estimateId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            estimateId = document.RootElement.GetProperty("id").GetGuid();
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/items", HttpStatusCode.OK,
            new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/submit", HttpStatusCode.OK);

        // estimate.submitted goes to customer account users
        Guid customerNotificationId;
        using (var list = await customer.GetAsync("/api/v1/notifications"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            var submitted = document.RootElement.EnumerateArray()
                .Single(item => item.GetProperty("type").GetString() == "estimate.submitted");
            customerNotificationId = submitted.GetProperty("id").GetGuid();
            Assert.Equal(estimateId, submitted.GetProperty("entityId").GetGuid());
            Assert.Equal(JsonValueKind.Null, submitted.GetProperty("readAt").ValueKind);
        }

        // Other users do not see the customer's notification
        using (var foreignList = await other.GetAsync("/api/v1/notifications"))
        {
            Assert.Equal(HttpStatusCode.OK, foreignList.StatusCode);
            using var document = JsonDocument.Parse(await foreignList.Content.ReadAsStringAsync());
            Assert.DoesNotContain(document.RootElement.EnumerateArray(),
                item => item.GetProperty("type").GetString() == "estimate.submitted");
        }

        using (var foreignRead = await PostAsync(other, $"/api/v1/notifications/{customerNotificationId}/read"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreignRead.StatusCode);
        }

        using (var markRead = await PostAsync(customer, $"/api/v1/notifications/{customerNotificationId}/read"))
        {
            Assert.Equal(HttpStatusCode.OK, markRead.StatusCode);
            using var document = JsonDocument.Parse(await markRead.Content.ReadAsStringAsync());
            Assert.NotEqual(JsonValueKind.Null, document.RootElement.GetProperty("readAt").ValueKind);
        }

        using (var unread = await customer.GetAsync("/api/v1/notifications?unreadOnly=true"))
        {
            using var document = JsonDocument.Parse(await unread.Content.ReadAsStringAsync());
            Assert.DoesNotContain(document.RootElement.EnumerateArray(),
                item => item.GetProperty("id").GetGuid() == customerNotificationId);
        }

        using (var missing = await PostAsync(customer, $"/api/v1/notifications/{Guid.NewGuid()}/read"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        // Reject version -> technician notified
        await PostExpectedAsync(customer, $"/api/v1/estimates/{estimateId}/reject", HttpStatusCode.OK,
            new { reason = "Too expensive" });

        Guid secondEstimateId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            secondEstimateId = document.RootElement.GetProperty("id").GetGuid();
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/estimates/{secondEstimateId}/items", HttpStatusCode.OK,
            new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 50m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/estimates/{secondEstimateId}/submit", HttpStatusCode.OK);
        await PostExpectedAsync(customer, $"/api/v1/estimates/{secondEstimateId}/approve", HttpStatusCode.OK);

        using (var technicianList = await technician.GetAsync("/api/v1/notifications"))
        {
            Assert.Equal(HttpStatusCode.OK, technicianList.StatusCode);
            using var document = JsonDocument.Parse(await technicianList.Content.ReadAsStringAsync());
            var types = document.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("type").GetString())
                .ToArray();
            Assert.Contains("estimate.rejected", types);
            Assert.Contains("estimate.approved", types);
        }

        // The technician role still cannot create appointments (role guard unchanged)
        using (var forbidden = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = DateTimeOffset.UtcNow.AddDays(1), endsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1) }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM notifications WHERE user_id = '{customerUserId}' AND type = 'estimate.submitted')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM notifications WHERE user_id = '{technicianId}' AND type = 'estimate.approved')"));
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

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'Notif Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'Notif Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'Notif Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
