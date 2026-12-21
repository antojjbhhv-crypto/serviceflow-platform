using System.Net;
using System.Text;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class CustomerEquipmentFlowIntegrationTests
{
    [PostgresFact]
    public async Task Customer_registration_equipment_and_request_flow_is_atomic_and_audited()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();

        using (var anonymous = harness.CreateAnonymousClient())
        using (var response = await anonymous.PostAsync(
                   "/api/v1/customers",
                   JsonContent(CustomerBody(tag))))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var withoutKey = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/customers",
            CustomerBody(tag),
            key: null));
        Assert.Equal(HttpStatusCode.BadRequest, withoutKey.StatusCode);

        Guid customerId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   CustomerBody(tag),
                   "s25-customer-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            var root = document.RootElement;
            customerId = root.GetProperty("id").GetGuid();
            Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
            Assert.Equal("Customer " + tag, root.GetProperty("name").GetString());
        }

        var categoryId = await InsertCategoryAsync(harness, "S25-CAT-" + tag, "Active Category", isActive: true);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-S25-" + tag, isActive: true);
        var assetBody = AssetBody(
            customerId,
            modelId,
            "S25 Asset " + tag,
            "SN-S25-" + tag,
            "Warehouse 1",
            "{\"cpu\":\"x64\"}");

        Guid assetId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   assetBody,
                   "s25-asset-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            var root = document.RootElement;
            assetId = root.GetProperty("id").GetGuid();
            Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
            Assert.Equal(customerId, root.GetProperty("customerId").GetGuid());
            Assert.Equal("Customer " + tag, root.GetProperty("customerName").GetString());
        }

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   assetBody,
                   "s25-asset-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            using var document = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
            Assert.Equal(assetId, document.RootElement.GetProperty("id").GetGuid());
        }

        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM assets WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM audit_logs WHERE action = 'asset.created' AND entity_id = '{assetId}'"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM outbox_events WHERE type = 'AssetRegistered' AND payload->>'assetId' = '{assetId}'"));

        using (var assets = await harness.Admin.GetAsync($"/api/v1/assets?customerId={customerId}"))
        {
            Assert.Equal(HttpStatusCode.OK, assets.StatusCode);
            using var document = JsonDocument.Parse(await assets.Content.ReadAsStringAsync());
            var items = document.RootElement;
            Assert.Equal(1, items.GetArrayLength());
            Assert.Equal(assetId, items[0].GetProperty("id").GetGuid());
            Assert.Equal("ACTIVE", items[0].GetProperty("status").GetString());
        }

        using (var customer = await harness.Admin.GetAsync($"/api/v1/customers/{customerId}"))
        {
            Assert.Equal(HttpStatusCode.OK, customer.StatusCode);
            using var document = JsonDocument.Parse(await customer.Content.ReadAsStringAsync());
            Assert.Equal("Customer " + tag, document.RootElement.GetProperty("name").GetString());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        var dispatcherName = "s25-dispatcher-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Printer is not responding",
            priority = "Normal"
        });

        Guid requestId;
        using (var request = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   requestBody,
                   "s25-request-" + tag)))
        {
            var requestJson = await request.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.Created, request.StatusCode);
            using var document = JsonDocument.Parse(requestJson);
            var root = document.RootElement;
            requestId = root.GetProperty("id").GetGuid();
            Assert.Equal("New", root.GetProperty("status").GetString());
            Assert.Matches(@"^SR-\d{4}-\d{6}$", root.GetProperty("number").GetString()!);
            Assert.Equal(customerId, root.GetProperty("customerId").GetGuid());
            Assert.Equal(assetId, root.GetProperty("assetId").GetGuid());
            Assert.Equal("Customer " + tag, root.GetProperty("customerName").GetString());
            Assert.Equal("S25 Asset " + tag, root.GetProperty("assetName").GetString());
        }

        using (var replay = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   requestBody,
                   "s25-request-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            using var document = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
            Assert.Equal(requestId, document.RootElement.GetProperty("id").GetGuid());
        }

        var otherRequestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Different problem description",
            priority = "Normal"
        });

        using (var conflict = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   otherRequestBody,
                   "s25-request-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            using var document = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
            Assert.Equal(
                "idempotency_key_conflict",
                document.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM service_requests WHERE customer_id = '{customerId}' AND asset_id = '{assetId}'"));

        using (var assets = await harness.Admin.GetAsync($"/api/v1/assets?customerId={customerId}"))
        using (var document = JsonDocument.Parse(await assets.Content.ReadAsStringAsync()))
        {
            Assert.Equal(assetId, document.RootElement[0].GetProperty("id").GetGuid());
        }
    }

    [PostgresFact]
    public async Task Asset_registration_validates_roles_customer_state_and_G3_model_activity()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, "ACTIVE");
        var activeCategoryId = await InsertCategoryAsync(harness, "S25-ACAT-" + tag, "Active Category", true);
        var inactiveCategoryId = await InsertCategoryAsync(harness, "S25-ICAT-" + tag, "Inactive Category", false);
        var activeModelId = await InsertModelAsync(harness, activeCategoryId, "Model-A-" + tag, true);
        var inactiveModelId = await InsertModelAsync(harness, activeCategoryId, "Model-I-" + tag, false);
        var modelUnderInactiveCategoryId = await InsertModelAsync(harness, inactiveCategoryId, "Model-IC-" + tag, true);

        using (var anonymous = harness.CreateAnonymousClient())
        using (var response = await anonymous.PostAsync(
                   "/api/v1/assets",
                   JsonContent(AssetBody(customerId, activeModelId, "Anonymous asset", "SN-ANON-" + tag, "HQ", ""))))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        foreach (var role in new[] { "Technician", "Manager", "WarehouseManager" })
        {
            var userName = $"s25-{role.ToLowerInvariant()}-" + tag;
            await harness.CreateUserAsync(userName, role);
            using var session = await harness.SignInAsync(userName);
            using var response = await session.SendAsync(G5HttpSession.CreatePost(
                "/api/v1/assets",
                AssetBody(customerId, activeModelId, "Forbidden asset", "SN-FORBIDDEN-" + tag, "HQ", ""),
                $"s25-forbidden-{role}-" + tag));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, activeModelId, "   ", "SN-NAME-" + tag, "HQ", ""),
                   "s25-blank-name-" + tag)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, activeModelId, "Reversed warranty", "SN-DATE-" + tag, "HQ", "",
                   purchasedOn: "2026-06-01", warrantyUntil: "2026-01-01"),
                   "s25-reversed-warranty-" + tag)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, inactiveModelId, "Inactive model", "SN-IMODEL-" + tag, "HQ", ""),
                   "s25-inactive-model-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, modelUnderInactiveCategoryId, "Inactive category", "SN-ICAT-" + tag, "HQ", ""),
                   "s25-inactive-category-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, Guid.NewGuid(), "Unknown model", "SN-UMODEL-" + tag, "HQ", ""),
                   "s25-unknown-model-" + tag)))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        Assert.Equal("0", await ScalarStringAsync(harness.ConnectionString, "SELECT count(*)::text FROM assets"));

        var inactiveCustomerId = await SeedCustomerAsync(harness, "INACTIVE");
        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(inactiveCustomerId, activeModelId, "Inactive customer", "SN-ICUST-" + tag, "HQ", ""),
                   "s25-inactive-customer-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var archivedCustomerId = await SeedCustomerAsync(harness, "ACTIVE");
        await harness.ExecuteSqlAsync(
            $"UPDATE customers SET archived_at = now(), archived_by = '{harness.AdminUserId}', archive_reason = 'closed' WHERE id = '{archivedCustomerId}'");
        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(archivedCustomerId, activeModelId, "Archived customer", "SN-ACUST-" + tag, "HQ", ""),
                   "s25-archived-customer-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        Assert.Equal("0", await ScalarStringAsync(harness.ConnectionString, "SELECT count(*)::text FROM assets"));

        Guid assetId;
        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets",
                   AssetBody(customerId, activeModelId, "Registered asset", "SN-OK-" + tag, "HQ", ""),
                   "s25-ok-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            assetId = document.RootElement.GetProperty("id").GetGuid();
        }

        Assert.Equal(
            activeModelId.ToString(),
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT equipment_model_id::text FROM assets WHERE id = '{assetId}'"));
    }

    private static string CustomerBody(string tag) =>
        JsonSerializer.Serialize(new
        {
            name = "Customer " + tag,
            contactPerson = "Owner",
            phone = "+1",
            email = $"customer-{tag}@test",
            address = "Address"
        });

    private static string AssetBody(
        Guid customerId,
        Guid? equipmentModelId,
        string name,
        string serialNumber,
        string location,
        string specifications,
        string? purchasedOn = null,
        string? warrantyUntil = null) =>
        JsonSerializer.Serialize(new
        {
            customerId,
            equipmentModelId,
            name,
            manufacturer = "Acme",
            modelName = "Model",
            serialNumber,
            purchasedOn,
            warrantyUntil,
            location,
            specifications
        });

    private static ByteArrayContent JsonContent(string json)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        return content;
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string status)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'Seed customer {customerId:N}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', '{status}', now(), now())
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

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
