using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class EstimateVersionedIntegrationTests
{
    [PostgresFact]
    public async Task Versioned_estimate_flow_versions_approval_decline_and_gates()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "EST-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "EstimateModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-EST-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);
        var partId = await SeedPartAsync(harness, "EST-PART-" + tag);

        var customerName = "estcust-" + tag;
        var customerUserId = await harness.CreateUserAsync(customerName, "Customer");
        await harness.ExecuteSqlAsync(
            $"INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES ('{customerId}', '{customerUserId}', NULL, now())");
        var otherCustomerName = "estother-" + tag;
        await harness.CreateUserAsync(otherCustomerName, "Customer");

        using var customer = await harness.SignInAsync(customerName);
        using var otherCustomer = await harness.SignInAsync(otherCustomerName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Estimate request " + tag, "est-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "est-order-" + tag);

        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Estimator fault", laborCost = 0m, partsCost = 0m });

        Assert.Equal("WaitingCustomer", await RequestStatusAsync(harness, requestId));
        Assert.Equal("AwaitingApproval", await WorkOrderStatusAsync(harness, workOrderId));

        // No estimate yet
        using (var none = await harness.Admin.GetAsync($"/api/v1/work-orders/{workOrderId}/estimates/latest"))
        {
            Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        }

        // Create draft v1 on a work order in AwaitingApproval
        Guid v1Id;
        using (var created = await PostEstimateAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            v1Id = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
            Assert.Equal("Draft", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("EUR", document.RootElement.GetProperty("currency").GetString());
        }

        // Items: validation and persistence
        using (var badKind = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Unknown", description = "x", quantity = 1m, unitPrice = 1m }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
        }

        using (var noPart = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Part", description = "Fan", quantity = 1m, unitPrice = 10m }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noPart.StatusCode);
        }

        using (var missingPart = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Part", description = "Fan", quantity = 1m, unitPrice = 10m, partId = Guid.NewGuid() }))
        {
            Assert.Equal(HttpStatusCode.NotFound, missingPart.StatusCode);
        }

        decimal totalAfterItems;
        using (var labor = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Labor", description = "Diagnostics", quantity = 1m, unitPrice = 1000.005m }))
        {
            Assert.Equal(HttpStatusCode.OK, labor.StatusCode);
        }

        using (var part = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Part", description = "Fan", quantity = 2m, unitPrice = 333.333m, partId }))
        {
            Assert.Equal(HttpStatusCode.OK, part.StatusCode);
        }

        Guid extraItemId;
        using (var extra = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Extra", description = "Shop fee", quantity = 1m, unitPrice = 0.005m }))
        {
            Assert.Equal(HttpStatusCode.OK, extra.StatusCode);
            using var document = JsonDocument.Parse(await extra.Content.ReadAsStringAsync());
            extraItemId = document.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("kind").GetString() == "Extra")
                .GetProperty("id").GetGuid();
            Assert.Equal(1000.01m, document.RootElement.GetProperty("laborTotal").GetDecimal());
            Assert.Equal(666.67m, document.RootElement.GetProperty("partsTotal").GetDecimal());
            Assert.Equal(0.01m, document.RootElement.GetProperty("extraTotal").GetDecimal());
            Assert.Equal(1666.69m, document.RootElement.GetProperty("total").GetDecimal());
        }

        totalAfterItems = 1666.69m;

        // Remove item and re-add
        using (var removed = await harness.Admin.SendAsync(new HttpRequestMessage(
                   HttpMethod.Delete, $"/api/v1/estimates/{v1Id}/items/{extraItemId}")))
        {
            Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
            using var document = JsonDocument.Parse(await removed.Content.ReadAsStringAsync());
            Assert.Equal(1666.68m, document.RootElement.GetProperty("total").GetDecimal());
        }

        using (var again = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Extra", description = "Shop fee", quantity = 1m, unitPrice = 0.01m }))
        {
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            using var document = JsonDocument.Parse(await again.Content.ReadAsStringAsync());
            Assert.Equal(totalAfterItems, document.RootElement.GetProperty("total").GetDecimal());
        }

        // Submit v1 (technician/dispatcher allowed); customer approval is pending
        using (var submitted = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
            using var document = JsonDocument.Parse(await submitted.Content.ReadAsStringAsync());
            Assert.Equal("PendingApproval", document.RootElement.GetProperty("status").GetString());
        }

        // Draft cannot be edited after submission
        using (var frozen = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Labor", description = "More", quantity = 1m, unitPrice = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, frozen.StatusCode);
        }

        // Another customer cannot see this estimate
        using (var foreign = await otherCustomer.GetAsync($"/api/v1/estimates/{v1Id}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        }

        // Reject v1 by the customer (version rejection keeps WO AWAITING_APPROVAL)
        using (var rejected = await customer.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{v1Id}/reject",
                   JsonSerializer.Serialize(new { reason = "Too expensive" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            using var document = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            Assert.Equal("Rejected", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Too expensive", document.RootElement.GetProperty("rejectionReason").GetString());
        }

        Assert.Equal("AwaitingApproval", await WorkOrderStatusAsync(harness, workOrderId));
        Assert.Equal("WaitingCustomer", await RequestStatusAsync(harness, requestId));

        // Rejected version is terminal
        using (var editRejected = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Id}/items",
                   new { kind = "Labor", description = "More", quantity = 1m, unitPrice = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, editRejected.StatusCode);
        }

        // New version v2
        Guid v2Id;
        using (var created = await PostEstimateAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            v2Id = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(2, document.RootElement.GetProperty("version").GetInt32());
        }

        using (var emptySubmit = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v2Id}/submit"))
        {
            Assert.Equal(HttpStatusCode.Conflict, emptySubmit.StatusCode);
        }

        await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v2Id}/items",
            new { kind = "Labor", description = "Diagnostics", quantity = 1m, unitPrice = 500m });
        await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v2Id}/items",
            new { kind = "Part", description = "Fan", quantity = 1m, unitPrice = 200m, partId });
        using (var submitted = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v2Id}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        }

        // Customer approves v2
        using (var approved = await customer.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{v2Id}/approve", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            using var document = JsonDocument.Parse(await approved.Content.ReadAsStringAsync());
            Assert.Equal("Approved", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(customerUserId, document.RootElement.GetProperty("approvedBy").GetGuid());
            Assert.Equal(700m, document.RootElement.GetProperty("total").GetDecimal());
            Assert.False(string.IsNullOrEmpty(document.RootElement.GetProperty("approvedAt").GetString()));
        }

        Assert.Equal("Approved", await WorkOrderStatusAsync(harness, workOrderId));
        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal("Approved", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT estimate_decision FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal(500m, await ScalarDecimalAsync(
            harness.ConnectionString, $"SELECT labor_cost FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal(200m, await ScalarDecimalAsync(
            harness.ConnectionString, $"SELECT parts_cost FROM work_orders WHERE id = '{workOrderId}'"));

        // Approved estimate is immutable: no new version, no edits, no approval/rejection
        using (var newVersion = await PostEstimateAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Conflict, newVersion.StatusCode);
        }

        using (var editApproved = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v2Id}/items",
                   new { kind = "Labor", description = "More", quantity = 1m, unitPrice = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, editApproved.StatusCode);
        }

        using (var secondApprove = await customer.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{v2Id}/approve", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, secondApprove.StatusCode);
        }

        using (var secondApproveByAdmin = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{v2Id}/approve", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, secondApproveByAdmin.StatusCode);
        }

        // DB partial unique and unique (work_order_id, version) reject direct duplicates
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => harness.ExecuteSqlAsync(
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, approved_by, approved_at, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 3, 'Approved', 0, 0, 0, 0, 'RUB', 0, 0, 0, '{customerUserId}', now(), '', now())
             """));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => harness.ExecuteSqlAsync(
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 2, 'Draft', 0, 0, 0, 0, 'RUB', 0, 0, 0, '', now())
             """));

        // Estimates list: customer sees both versions, ordering newest first
        using (var list = await customer.GetAsync($"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            var versions = document.RootElement.EnumerateArray()
                .Select(element => element.GetProperty("version").GetInt32())
                .ToArray();
            Assert.Equal(new[] { 2, 1 }, versions);
        }

        // Second work order: draft decline closes the request and rejects the order
        var secondRequestId = await CreateRequestAsync(harness, customerId, assetId, "Decline request " + tag, "est-req2-" + tag);
        var secondWorkOrderId = await CreateWorkOrderAsync(harness, secondRequestId, technicianId, "est-order2-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{secondWorkOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{secondWorkOrderId}/diagnosis",
            new { diagnosis = "Second fault", laborCost = 0m, partsCost = 0m });

        Guid v1Second;
        using (var created = await PostEstimateAsync(harness.Admin, $"/api/v1/work-orders/{secondWorkOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            v1Second = document.RootElement.GetProperty("id").GetGuid();
        }

        await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{v1Second}/items",
            new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m });

        using (var declined = await customer.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{v1Second}/decline",
                   JsonSerializer.Serialize(new { reason = "Do not repair" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, declined.StatusCode);
            using var document = JsonDocument.Parse(await declined.Content.ReadAsStringAsync());
            Assert.Equal("Rejected", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal("Rejected", await WorkOrderStatusAsync(harness, secondWorkOrderId));
        Assert.Equal("Closed", await RequestStatusAsync(harness, secondRequestId));
        Assert.Equal("Do not repair", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT closed_reason FROM service_requests WHERE id = '{secondRequestId}'"));
        Assert.Equal("Rejected", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT estimate_decision FROM work_orders WHERE id = '{secondWorkOrderId}'"));

        // Audit and outbox events were written
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'Estimate' AND entity_id = '{v2Id}' AND action = 'estimate.approved')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'EstimateApproved' AND payload->>'estimateId' = '{v2Id}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'EstimateVersionRejected' AND payload->>'estimateId' = '{v1Id}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'RepairDeclined' AND payload->>'estimateId' = '{v1Second}')"));

        // Technician not assigned gets 403; warehouse manager gets 403 on write
        var otherTechName = "esttech-" + tag;
        await harness.CreateUserAsync(otherTechName, "Technician");
        using var otherTech = await harness.SignInAsync(otherTechName);
        var thirdRequestId = await CreateRequestAsync(harness, customerId, assetId, "Tech scope " + tag, "est-req3-" + tag);
        var thirdWorkOrderId = await CreateWorkOrderAsync(harness, thirdRequestId, technicianId, "est-order3-" + tag);
        using (var foreignDraft = await PostEstimateAsync(otherTech, $"/api/v1/work-orders/{thirdWorkOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, foreignDraft.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Estimate_route_roles_block_customer_writes_and_allow_dispatcher_draft()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "EST2-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "EstimateModel2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-EST2-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var customerName = "estcust2-" + tag;
        await harness.CreateUserAsync(customerName, "Customer");
        using var customer = await harness.SignInAsync(customerName);
        var dispatcherName = "estdisp-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        var warehouseName = "estwh-" + tag;
        await harness.CreateUserAsync(warehouseName, "WarehouseManager");
        using var warehouse = await harness.SignInAsync(warehouseName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Estimate roles " + tag, "est2-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "est2-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Second fault", laborCost = 0m, partsCost = 0m });

        // Customer cannot create drafts
        using (var customerDraft = await PostEstimateAsync(customer, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, customerDraft.StatusCode);
        }

        // Warehouse manager cannot create drafts
        using (var warehouseDraft = await PostEstimateAsync(warehouse, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, warehouseDraft.StatusCode);
        }

        // Dispatcher can create draft and add item
        Guid estimateId;
        using (var dispatcherDraft = await PostEstimateAsync(dispatcher, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, dispatcherDraft.StatusCode);
            using var document = JsonDocument.Parse(await dispatcherDraft.Content.ReadAsStringAsync());
            estimateId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var item = await PostEstimateAsync(dispatcher, $"/api/v1/estimates/{estimateId}/items",
                   new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m }))
        {
            Assert.Equal(HttpStatusCode.OK, item.StatusCode);
        }

        // G9 default currency EUR is persisted as CHAR(3) and echoed
        Assert.Equal("EUR", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT currency FROM estimates WHERE id = '{estimateId}'"));

        // Customer without membership cannot approve (403), dispatcher cannot approve (403 by role)
        using (var dispatcherApprove = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{estimateId}/approve", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, dispatcherApprove.StatusCode);
        }

        using (var submit = await PostEstimateAsync(dispatcher, $"/api/v1/estimates/{estimateId}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        }

        using (var customerApprove = await customer.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/estimates/{estimateId}/approve", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, customerApprove.StatusCode);
        }

        // Customer without membership cannot read
        using (var customerGet = await customer.GetAsync($"/api/v1/estimates/{estimateId}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, customerGet.StatusCode);
        }

        // Missing estimate -> 404 for staff
        using (var missing = await dispatcher.GetAsync($"/api/v1/estimates/{Guid.NewGuid()}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Concurrent_estimate_approvals_allow_exactly_one_winner()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "EST3-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "EstimateModel3-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-EST3-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Race " + tag, "est3-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "est3-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Race fault", laborCost = 0m, partsCost = 0m });

        Guid estimateId;
        using (var created = await PostEstimateAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            estimateId = document.RootElement.GetProperty("id").GetGuid();
        }

        await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/items",
            new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m });
        using (var submitted = await PostEstimateAsync(harness.Admin, $"/api/v1/estimates/{estimateId}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        }

        using var sessionA = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        using var sessionB = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        var responses = await Task.WhenAll(
            sessionA.SendAsync(G5HttpSession.CreatePost($"/api/v1/estimates/{estimateId}/approve", "{}", key: null)),
            sessionB.SendAsync(G5HttpSession.CreatePost($"/api/v1/estimates/{estimateId}/approve", "{}", key: null)));
        var codes = responses.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 200, 409 }, codes);
        Assert.Equal("Approved", await WorkOrderStatusAsync(harness, workOrderId));
        Assert.Equal("Accepted", await RequestStatusAsync(harness, requestId));
        Assert.Equal(1, await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT count(*)::int FROM estimates WHERE work_order_id = '{workOrderId}' AND status = 'Approved'"));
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
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> PostEstimateAsync(
        G5HttpSession session,
        string path,
        object? body = null) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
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
             VALUES ('{customerId}', '{harness.BranchId}', 'Estimate Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'Estimate Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'Estimate Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static async Task<Guid> SeedPartAsync(G5HttpHarness harness, string sku)
    {
        var partId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO parts (id, sku, name, unit, unit_price, is_active)
             VALUES ('{partId}', '{sku}', 'Estimate part', 'pcs', 100.00, true)
             """);
        return partId;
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
             VALUES ('{technicianId}', '{harness.BranchId}', 'esttech-{unique}@test', 'ESTTECH-{unique}@TEST',
                     'esttech-{unique}', 'ESTTECH-{unique}', false, false, false, true, 0, 'Estimate Tech {tag}', 'ACTIVE', now(), now());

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

    private static async Task<int> ScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task<decimal> ScalarDecimalAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToDecimal(await command.ExecuteScalarAsync() ?? 0m);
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
