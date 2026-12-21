using System.Net;
using System.Text;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class BranchScopeWriteIntegrationTests
{
    [PostgresFact]
    public async Task Foreign_branch_dispatcher_cannot_mutate_customer_asset_or_service_request()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchB = await CreateBranchAsync(harness, "W-" + tag[..8]);
        var dispatcherName = "s83-foreign-dispatcher-" + tag;
        var dispatcherId = await harness.CreateUserAsync(dispatcherName, "Dispatcher", grantBranchAccess: false);
        await SetUserHomeBranchAsync(harness, dispatcherId, branchB);
        await GrantBranchAccessAsync(harness, dispatcherId, branchB);
        using var foreign = await harness.SignInAsync(dispatcherName);

        Guid customerId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(tag),
                   "s83-branch-customer-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var read = await foreign.GetAsync($"/api/v1/customers/{customerId}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        }

        using (var update = await SendJsonAsync(
                   foreign,
                   HttpMethod.Put,
                   $"/api/v1/customers/{customerId}",
                   JsonSerializer.Serialize(new
                   {
                       name = "Foreign Update " + tag,
                       contactPerson = "Owner",
                       phone = "+971-50-000-0000",
                       email = $"foreign-update-{tag}@example.test",
                       address = "Foreign address"
                   })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        }

        using (var deactivate = await SendJsonAsync(
                   foreign,
                   HttpMethod.Post,
                   $"/api/v1/customers/{customerId}/deactivate",
                   JsonSerializer.Serialize(new { reason = "Foreign deactivation" })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, deactivate.StatusCode);
        }

        var assetBody = JsonSerializer.Serialize(new
        {
            customerId,
            equipmentModelId = (Guid?)null,
            name = "Foreign Asset",
            manufacturer = "Acme",
            modelName = "FM-" + tag,
            serialNumber = "SN-FOREIGN-" + tag,
            purchasedOn = (string?)null,
            warrantyUntil = (string?)null,
            location = "HQ",
            specifications = ""
        });

        using (var createAsset = await foreign.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets", assetBody, "s83-branch-asset-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, createAsset.StatusCode);
        }

        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Branch Asset', 'Acme', 'M-{tag}', 'SN-{tag}', NULL, NULL, 'HQ', '', 'ACTIVE', now());
             """);

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Foreign service request",
            priority = "High"
        });

        using (var createRequest = await foreign.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", requestBody, "s83-branch-request-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, createRequest.StatusCode);
        }

        Assert.Equal(
            0,
            await CountAsync(
                harness,
                $"SELECT count(*)::int FROM audit_logs WHERE action IN ('customer.updated', 'customer.deactivated', 'asset.created', 'request.created') AND (entity_id = '{customerId}' OR entity_id = '{assetId}')"));
        Assert.Equal(
            0,
            await CountAsync(harness, $"SELECT count(*)::int FROM service_requests WHERE customer_id = '{customerId}'"));

        var sameBranchName = "s83-own-dispatcher-" + tag;
        await harness.CreateUserAsync(sameBranchName, "Dispatcher");
        using var sameBranch = await harness.SignInAsync(sameBranchName);
        using (var update = await SendJsonAsync(
                   sameBranch,
                   HttpMethod.Put,
                   $"/api/v1/customers/{customerId}",
                   JsonSerializer.Serialize(new
                   {
                       name = "Own Update " + tag,
                       contactPerson = "Owner",
                       phone = "+971-50-000-0000",
                       email = $"own-update-{tag}@example.test",
                       address = "Own address"
                   })))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        await GrantBranchAccessAsync(harness, dispatcherId, harness.BranchId);
        using (var update = await SendJsonAsync(
                   foreign,
                   HttpMethod.Put,
                   $"/api/v1/customers/{customerId}",
                   JsonSerializer.Serialize(new
                   {
                       name = "Granted Update " + tag,
                       contactPerson = "Owner",
                       phone = "+971-50-000-0000",
                       email = $"granted-update-{tag}@example.test",
                       address = "Granted address"
                   })))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Foreign_branch_dispatcher_cannot_run_work_order_commands_or_reserve_parts()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchB = await CreateBranchAsync(harness, "W-" + tag[..8]);
        var dispatcherName = "s83-wo-foreign-" + tag;
        var dispatcherId = await harness.CreateUserAsync(dispatcherName, "Dispatcher", grantBranchAccess: false);
        await SetUserHomeBranchAsync(harness, dispatcherId, branchB);
        await GrantBranchAccessAsync(harness, dispatcherId, branchB);
        using var foreign = await harness.SignInAsync(dispatcherName);

        Guid customerId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(tag),
                   "s83-wo-customer-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        Guid assetId;
        var assetBody = JsonSerializer.Serialize(new
        {
            customerId,
            equipmentModelId = (Guid?)null,
            name = "Work Order Asset",
            manufacturer = "Acme",
            modelName = "WO-" + tag,
            serialNumber = "SN-WO-" + tag,
            purchasedOn = (string?)null,
            warrantyUntil = (string?)null,
            location = "HQ",
            specifications = ""
        });
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/assets", assetBody, "s83-wo-asset-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            assetId = document.RootElement.GetProperty("id").GetGuid();
        }

        var technicianName = "s83-wo-technician-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");

        Guid requestId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests",
                   JsonSerializer.Serialize(new
                   {
                       customerId,
                       assetId,
                       description = "Work order source request",
                       priority = "Normal"
                   }),
                   "s83-wo-request-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            requestId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var triaged = await harness.Admin.SendAsync(
                   new HttpRequestMessage(HttpMethod.Post, $"/api/v1/requests/{requestId}/triage")))
        {
            Assert.Equal(HttpStatusCode.OK, triaged.StatusCode);
        }

        Guid workOrderId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/work-orders",
                   JsonSerializer.Serialize(new { serviceRequestId = requestId, technicianId }),
                   "s83-wo-order-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            workOrderId = document.RootElement.GetProperty("id").GetGuid();
        }

        Guid partId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/parts",
                   JsonSerializer.Serialize(new
                   {
                       sku = "SKU-" + tag,
                       name = "Branch Part " + tag,
                       unit = "pcs",
                       unitPrice = 10.50m
                   }),
                   "s83-wo-part-0001-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            partId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var start = await foreign.SendAsync(
                   new HttpRequestMessage(HttpMethod.Post, $"/api/v1/work-orders/{workOrderId}/diagnosis/start")))
        {
            Assert.Equal(HttpStatusCode.Forbidden, start.StatusCode);
        }

        using (var appointment = await SendJsonAsync(
                   foreign,
                   HttpMethod.Post,
                   $"/api/v1/work-orders/{workOrderId}/appointments",
                   JsonSerializer.Serialize(new
                   {
                       technicianId,
                       startsAt = "2026-12-20T09:00:00Z",
                       endsAt = "2026-12-20T10:00:00Z",
                       note = "foreign"
                   })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, appointment.StatusCode);
        }

        using (var cancel = await SendJsonAsync(
                   foreign,
                   HttpMethod.Post,
                   $"/api/v1/work-orders/{workOrderId}/cancel",
                   JsonSerializer.Serialize(new
                   {
                       reason = "Foreign cancel",
                       initiator = "SERVICE_CENTER",
                       reasonCode = "OTHER"
                   })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        }

        using (var reserve = await SendJsonAsync(
                   foreign,
                   HttpMethod.Post,
                   $"/api/v1/work-orders/{workOrderId}/reservations",
                   JsonSerializer.Serialize(new { partId, quantity = 1 })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, reserve.StatusCode);
        }

        using (var estimates = await foreign.GetAsync($"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, estimates.StatusCode);
        }

        Assert.Equal(
            "Draft",
            await ScalarStringAsync(harness, $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal(
            0,
            await CountAsync(
                harness,
                $"SELECT count(*)::int FROM part_reservations WHERE work_order_id = '{workOrderId}'"));
        Assert.Equal(
            0,
            await CountAsync(
                harness,
                $"SELECT count(*)::int FROM appointments WHERE work_order_id = '{workOrderId}'"));
        Assert.Equal(
            0,
            await CountAsync(
                harness,
                $"SELECT count(*)::int FROM audit_logs WHERE entity_id = '{workOrderId}' AND action IN ('workorder.cancelled', 'workorder.diagnosis', 'appointment.created')"));
        Assert.Equal(0, harness.InventoryCalls);

        var sameBranchName = "s83-wo-own-" + tag;
        await harness.CreateUserAsync(sameBranchName, "Dispatcher");
        using var sameBranch = await harness.SignInAsync(sameBranchName);
        using (var start = await sameBranch.SendAsync(
                   new HttpRequestMessage(HttpMethod.Post, $"/api/v1/work-orders/{workOrderId}/diagnosis/start")))
        {
            Assert.Equal(HttpStatusCode.OK, start.StatusCode);
            using var document = JsonDocument.Parse(await start.Content.ReadAsStringAsync());
            Assert.Equal("Diagnosis", document.RootElement.GetProperty("status").GetString());
        }
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(
        G5HttpSession session,
        HttpMethod method,
        string path,
        string body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await session.SendAsync(request);
    }

    private static async Task<Guid> CreateBranchAsync(G5HttpHarness harness, string code)
    {
        var branchId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ('{branchId}', '{code}', 'Branch {code}', 'UTC', true, now());
             """);
        return branchId;
    }

    private static Task SetUserHomeBranchAsync(G5HttpHarness harness, Guid userId, Guid branchId) =>
        harness.ExecuteSqlAsync($"UPDATE users SET branch_id = '{branchId}' WHERE id = '{userId}'");

    private static Task GrantBranchAccessAsync(G5HttpHarness harness, Guid userId, Guid branchId) =>
        harness.ExecuteSqlAsync(
            $"INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES ('{userId}', '{branchId}', NULL, now())");

    private static async Task<int> CountAsync(G5HttpHarness harness, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task<string> ScalarStringAsync(G5HttpHarness harness, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }
}
