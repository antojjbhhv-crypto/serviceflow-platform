using System.Net;
using System.Text;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class AssetCommandsIntegrationTests
{
    [PostgresFact]
    public async Task Asset_read_and_update_enforce_G3_model_activity_and_expose_S23_fields()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var activeCategoryId = await InsertCategoryAsync(harness, "S24-CAT-" + tag, "Active Category", true);
        var inactiveCategoryId = await InsertCategoryAsync(harness, "S24-ICAT-" + tag, "Inactive Category", false);
        var activeModelId = await InsertModelAsync(harness, activeCategoryId, "Model-A-" + tag, true);
        var inactiveModelId = await InsertModelAsync(harness, activeCategoryId, "Model-I-" + tag, false);
        var modelUnderInactiveCategoryId = await InsertModelAsync(harness, inactiveCategoryId, "Model-IC-" + tag, true);
        var assetId = await InsertAssetAsync(harness, customerId, activeModelId, "SN-" + tag, "Asset before");

        using (var anonymous = harness.CreateAnonymousClient())
        using (var response = await anonymous.GetAsync($"/api/v1/assets/{assetId}"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await harness.Admin.GetAsync($"/api/v1/assets/{assetId}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
            Assert.Equal("Asset before", root.GetProperty("name").GetString());
            Assert.Equal("Customer " + tag, root.GetProperty("customerName").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("inventoryNumber").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("archivedAt").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("archivedBy").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("archiveReason").ValueKind);
        }

        var inventoryNumber = "INV-" + tag;
        var updateBody = AssetBody(
            activeModelId,
            "Updated Asset",
            "Acme",
            "Model-A-" + tag,
            "SN-" + tag,
            "2025-01-02",
            "2026-01-02",
            "Warehouse 2",
            "{\"cpu\":\"x64\"}",
            inventoryNumber);

        using (var response = await PutAssetAsync(harness, assetId, updateBody))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.Equal("Updated Asset", root.GetProperty("name").GetString());
            Assert.Equal("Warehouse 2", root.GetProperty("location").GetString());
            Assert.Equal(inventoryNumber, root.GetProperty("inventoryNumber").GetString());
            Assert.Equal("2025-01-02", root.GetProperty("purchasedOn").GetString());
            Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
        }

        using (var response = await PutAssetAsync(
                   harness,
                   assetId,
                   AssetBody(
                       inactiveModelId,
                       "Must fail",
                       "Acme",
                       "Model-A-" + tag,
                       "SN-" + tag,
                       null,
                       null,
                       "HQ",
                       "",
                       null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PutAssetAsync(
                   harness,
                   assetId,
                   AssetBody(
                       modelUnderInactiveCategoryId,
                       "Must fail",
                       "Acme",
                       "Model-A-" + tag,
                       "SN-" + tag,
                       null,
                       null,
                       "HQ",
                       "",
                       null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        Assert.Equal(
            activeModelId.ToString(),
            await ScalarStringAsync(harness.ConnectionString, $"SELECT equipment_model_id::text FROM assets WHERE id = '{assetId}'"));
        Assert.Equal(
            "Updated Asset",
            await ScalarStringAsync(harness.ConnectionString, $"SELECT name FROM assets WHERE id = '{assetId}'"));

        await harness.ExecuteSqlAsync($"UPDATE equipment_models SET is_active = false WHERE id = '{activeModelId}'");
        using (var response = await PutAssetAsync(
                   harness,
                   assetId,
                   AssetBody(
                       activeModelId,
                       "Updated with inactive model",
                       "Acme",
                       "Model-A-" + tag,
                       "SN-" + tag,
                       null,
                       null,
                       "Warehouse 3",
                       "",
                       inventoryNumber)))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Updated with inactive model", document.RootElement.GetProperty("name").GetString());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(
            "2",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM audit_logs WHERE action = 'asset.updated' AND entity_type = 'Asset' AND entity_id = '{assetId}'"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT count(DISTINCT type)::text FROM outbox_events WHERE type = 'AssetUpdated'"));
    }

    [PostgresFact]
    public async Task Asset_lifecycle_commands_validate_reason_roles_active_work_and_archive()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S24-LIFE-" + tag, "Lifecycle Category", true);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-Life-" + tag, true);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-LIFE-" + tag, "Lifecycle Asset");

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/out-of-service", "   "))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/out-of-service", new string('a', 1001)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/out-of-service", new string('a', 1000)))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("OUT_OF_SERVICE", document.RootElement.GetProperty("status").GetString());
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/return-to-service", "Returned"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/out-of-service", "Maintenance"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Contains(
            "\"status_before\":\"ACTIVE\"",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT details FROM audit_logs WHERE action = 'asset.out_of_service' AND entity_id = '{assetId}' ORDER BY created_at DESC LIMIT 1"));
        Assert.Contains(
            "\"status_after\":\"OUT_OF_SERVICE\"",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT details FROM audit_logs WHERE action = 'asset.out_of_service' AND entity_id = '{assetId}' ORDER BY created_at DESC LIMIT 1"));
        Assert.Equal(
            "OUT_OF_SERVICE",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT payload->>'status' FROM outbox_events WHERE type = 'AssetMarkedOutOfService' ORDER BY occurred_at DESC LIMIT 1"));

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/return-to-service", "Back in service"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        var requestId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, created_at, updated_at)
             VALUES ('{requestId}', 'S24-REQ-{tag}', '{customerId}', '{assetId}', '{harness.BranchId}', 'Active request', 'Normal', 'Triaged', '{harness.AdminUserId}', now(), now())
             """);

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/retire", "End of life"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        Assert.Equal(
            "ACTIVE",
            await ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM assets WHERE id = '{assetId}'"));

        await harness.ExecuteSqlAsync($"UPDATE service_requests SET status = 'Closed' WHERE id = '{requestId}'");

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/retire", "End of life"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("RETIRED", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(
            "RETIRED",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT payload->>'status' FROM outbox_events WHERE type = 'AssetRetired' ORDER BY occurred_at DESC LIMIT 1"));

        var dispatcherName = "s24-dispatcher-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        using (var response = await dispatcher.SendAsync(
                   G5HttpSession.CreatePost($"/api/v1/assets/{assetId}/archive", ReasonBody("Forbidden archive"), key: null)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        var technicianName = "s24-technician-" + tag;
        await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);
        using (var response = await technician.SendAsync(
                   G5HttpSession.CreatePost($"/api/v1/assets/{assetId}/retire", ReasonBody("Forbidden retire"), key: null)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/archive", "   "))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/archive", "Asset end of life"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.Equal("RETIRED", root.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.String, root.GetProperty("archivedAt").ValueKind);
            Assert.Equal(harness.AdminUserId, root.GetProperty("archivedBy").GetGuid());
            Assert.Equal("Asset end of life", root.GetProperty("archiveReason").GetString());
        }

        var archivedAuditDetails = await ScalarStringAsync(
            harness.ConnectionString,
            $"SELECT details FROM audit_logs WHERE action = 'asset.archived' AND entity_id = '{assetId}' ORDER BY created_at DESC LIMIT 1");
        Assert.Contains("\"status_before\":\"RETIRED\"", archivedAuditDetails);
        Assert.Contains("\"status_after\":\"RETIRED\"", archivedAuditDetails);
        Assert.Contains("\"reason\":\"Asset end of life\"", archivedAuditDetails);
        Assert.Contains("\"request_id\":", archivedAuditDetails);
        Assert.Equal(
            "Asset end of life",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT payload->>'archiveReason' FROM outbox_events WHERE type = 'AssetArchived' ORDER BY occurred_at DESC LIMIT 1"));

        using (var response = await PutAssetAsync(
                   harness,
                   assetId,
                   AssetBody(modelId, "Archived update", "Acme", "Model-Life-" + tag, "SN-LIFE-" + tag, null, null, "HQ", "", null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/out-of-service", "Archived command"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/retire", "Archived command"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostReasonAsync(harness, $"/api/v1/assets/{assetId}/archive", "Archived twice"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Asset_registration_is_available_to_dispatcher_and_records_actor_audit_and_unknown_customer_404()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var dispatcherName = "s24-reg-dispatcher-" + tag;
        var dispatcherId = await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);

        var body = JsonSerializer.Serialize(new
        {
            customerId,
            equipmentModelId = (Guid?)null,
            name = "Registered Asset",
            manufacturer = "Acme",
            modelName = "Model-R-" + tag,
            serialNumber = "SN-REG-" + tag,
            purchasedOn = "2025-01-02",
            warrantyUntil = "2026-01-02",
            location = "Warehouse 1",
            specifications = ""
        });

        Guid assetId;
        using (var response = await dispatcher.SendAsync(
                   G5HttpSession.CreatePost("/api/v1/assets", body, "s24-register-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            assetId = root.GetProperty("id").GetGuid();
            Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
            Assert.Equal("Registered Asset", root.GetProperty("name").GetString());
            Assert.Equal(customerId, root.GetProperty("customerId").GetGuid());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("equipmentModelId").ValueKind);
        }

        Assert.Equal(
            dispatcherId.ToString(),
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT user_id::text FROM audit_logs WHERE action = 'asset.created' AND entity_id = '{assetId}'"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT count(*)::text FROM outbox_events WHERE type = 'AssetRegistered'"));

        var unknownCustomerBody = JsonSerializer.Serialize(new
        {
            customerId = Guid.NewGuid(),
            equipmentModelId = (Guid?)null,
            name = "Unknown customer asset",
            manufacturer = "Acme",
            modelName = "Model-U",
            serialNumber = "SN-UNKNOWN-" + tag,
            purchasedOn = (string?)null,
            warrantyUntil = (string?)null,
            location = "HQ",
            specifications = ""
        });

        using (var response = await dispatcher.SendAsync(
                   G5HttpSession.CreatePost("/api/v1/assets", unknownCustomerBody, "s24-register-unknown-" + tag)))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        Assert.Equal(
            "1",
            await ScalarStringAsync(harness.ConnectionString, "SELECT count(*)::text FROM assets"));
    }

    private static string AssetBody(
        Guid? equipmentModelId,
        string name,
        string manufacturer,
        string modelName,
        string serialNumber,
        string? purchasedOn,
        string? warrantyUntil,
        string location,
        string specifications,
        string? inventoryNumber) =>
        JsonSerializer.Serialize(new
        {
            equipmentModelId,
            name,
            manufacturer,
            modelName,
            serialNumber,
            purchasedOn,
            warrantyUntil,
            location,
            specifications,
            inventoryNumber
        });

    private static string ReasonBody(string reason) => JsonSerializer.Serialize(new { reason });

    private static Task<HttpResponseMessage> PutAssetAsync(G5HttpHarness harness, Guid assetId, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/assets/{assetId}")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body))
        };
        request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        return harness.Admin.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostReasonAsync(G5HttpHarness harness, string path, string reason) =>
        harness.Admin.SendAsync(G5HttpSession.CreatePost(path, ReasonBody(reason), key: null));

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(
        G5HttpHarness harness,
        string code,
        string name,
        bool isActive)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', '{name}', {isActive.ToString().ToLowerInvariant()})
             """);
        return categoryId;
    }

    private static async Task<Guid> InsertModelAsync(
        G5HttpHarness harness,
        Guid categoryId,
        string modelName,
        bool isActive)
    {
        var modelId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications, is_active)
             VALUES ('{modelId}', '{categoryId}', 'Acme', '{modelName}', NULL, {isActive.ToString().ToLowerInvariant()})
             """);
        return modelId;
    }

    private static async Task<Guid> InsertAssetAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid modelId,
        string serialNumber,
        string name)
    {
        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', '{modelId}', '{name}', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
