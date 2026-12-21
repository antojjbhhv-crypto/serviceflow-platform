using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class EstimateG9IntegrationTests
{
    [PostgresFact]
    public async Task Estimate_g9_currency_tax_valid_until_and_terms_flow()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "G9-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "G9Model-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-G9-" + tag);
        var technicianId = await harness.CreateUserAsync("g9tech-" + tag, "Technician");
        var dispatcherName = "g9disp-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        var customerName = "g9cust-" + tag;
        var customerUserId = await harness.CreateUserAsync(customerName, "Customer");
        await harness.ExecuteSqlAsync(
            $"INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES ('{customerId}', '{customerUserId}', NULL, now())");
        using var customer = await harness.SignInAsync(customerName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "G9 request " + tag, "g9-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "g9-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "G9 fault", laborCost = 0m, partsCost = 0m });

        // Reload helper: a fresh GET returns persisted totals including the just-added item.
        async Task<JsonElement> GetEstimateJsonAsync(Guid estimateId)
        {
            using var response = await harness.Admin.GetAsync($"/api/v1/estimates/{estimateId}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return document.RootElement.Clone();
        }

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var validUntil = today.AddDays(30);

        // 1. Defaults: EUR, tax 0, totalWithTax == total, validUntil null
        Guid defaultId;
        using (var created = await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            defaultId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("EUR", document.RootElement.GetProperty("currency").GetString());
            Assert.Equal(0m, document.RootElement.GetProperty("taxRate").GetDecimal());
            Assert.Equal(0m, document.RootElement.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(0m, document.RootElement.GetProperty("totalWithTax").GetDecimal());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("validUntil").ValueKind);
        }

        using (var item = await PostAsync(harness, $"/api/v1/estimates/{defaultId}/items",
                   new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m }))
        {
            Assert.Equal(HttpStatusCode.OK, item.StatusCode);
        }

        {
            var json = await GetEstimateJsonAsync(defaultId);
            Assert.Equal(100m, json.GetProperty("total").GetDecimal());
            Assert.Equal(0m, json.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(100m, json.GetProperty("totalWithTax").GetDecimal());
        }

        // 2. Explicit currency + tax + valid_until on create
        Guid customId;
        using (var created = await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimates",
                   new { currency = "usd", taxRate = 19m, validUntil = validUntil }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(2, document.RootElement.GetProperty("version").GetInt32());
            Assert.Equal("USD", document.RootElement.GetProperty("currency").GetString());
            Assert.Equal(19m, document.RootElement.GetProperty("taxRate").GetDecimal());
            Assert.Equal(validUntil.ToString("yyyy-MM-dd"), document.RootElement.GetProperty("validUntil").GetString());
        }

        // Currency is fixed per version: there is no API to change it
        using (var item = await PostAsync(harness, $"/api/v1/estimates/{customId}/items",
                   new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 333.33m }))
        {
            Assert.Equal(HttpStatusCode.OK, item.StatusCode);
        }

        {
            var json = await GetEstimateJsonAsync(customId);
            Assert.Equal(333.33m, json.GetProperty("total").GetDecimal());
            Assert.Equal(63.33m, json.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(396.66m, json.GetProperty("totalWithTax").GetDecimal());
        }

        // 3. Validation of currency, tax and valid_until
        foreach (var body in new object[]
                 {
                     new { currency = "CHF" },
                     new { currency = "RUBLE" },
                     new { taxRate = -1m },
                     new { taxRate = 100.01m },
                     new { validUntil = today.AddDays(-1) },
                     new { validUntil = today.AddDays(400) }
                 })
        {
            using var invalid = await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimates", body);
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest,
                $"{JsonSerializer.Serialize(body)} -> {invalid.StatusCode}: {await invalid.Content.ReadAsStringAsync()}");
        }

        // 4. SetEstimateTerms on a DRAFT version
        using (var terms = await PutAsync(harness.Admin, $"/api/v1/estimates/{customId}/terms",
                   new { taxRate = 7m, validUntil = (DateOnly?)null }))
        {
            Assert.Equal(HttpStatusCode.OK, terms.StatusCode);
            using var document = JsonDocument.Parse(await terms.Content.ReadAsStringAsync());
            Assert.Equal(7m, document.RootElement.GetProperty("taxRate").GetDecimal());
            Assert.Equal(23.33m, document.RootElement.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(356.66m, document.RootElement.GetProperty("totalWithTax").GetDecimal());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("validUntil").ValueKind);
            Assert.Equal("USD", document.RootElement.GetProperty("currency").GetString());
        }

        using (var badTerms = await PutAsync(harness.Admin, $"/api/v1/estimates/{customId}/terms", new { taxRate = 19m, validUntil = today.AddDays(-5) }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badTerms.StatusCode);
        }

        using (var customerTerms = await PutAsync(customer, $"/api/v1/estimates/{customId}/terms", new { taxRate = 19m }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, customerTerms.StatusCode);
        }

        using (var missing = await PutAsync(harness.Admin, $"/api/v1/estimates/{Guid.NewGuid()}/terms", new { taxRate = 19m }))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        // On a terminal customId=REJECTED version (after G9 failure), tax cannot be changed;
        // re-check on a fresh DRAFT with explicit tax below. First finish proving terms freeze:
        using (var submitted = await PostAsync(harness, $"/api/v1/estimates/{customId}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        }

        using (var termsPending = await PutAsync(harness.Admin, $"/api/v1/estimates/{customId}/terms", new { taxRate = 19m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, termsPending.StatusCode);
        }

        // 5. Approve stores tax and validUntil; order gets the pre-tax estimate totals
        using (var approved = await PostAsync(harness, $"/api/v1/estimates/{customId}/approve"))
        {
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            using var document = JsonDocument.Parse(await approved.Content.ReadAsStringAsync());
            Assert.Equal("Approved", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(7m, document.RootElement.GetProperty("taxRate").GetDecimal());
            Assert.Equal(23.33m, document.RootElement.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(356.66m, document.RootElement.GetProperty("totalWithTax").GetDecimal());
        }

        Assert.Equal("EUR", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT currency FROM estimates WHERE id = '{defaultId}'"));
        Assert.Equal("USD", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT currency FROM estimates WHERE id = '{customId}'"));
        Assert.Equal(333.33m, decimal.Parse(await ScalarStringAsync(harness.ConnectionString,
            $"SELECT (labor_cost + parts_cost)::text FROM work_orders WHERE id = '{workOrderId}'"), System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'Estimate' AND entity_id = '{customId}' AND action = 'estimate.terms.updated')"));

        // After approval new versions are not created (EST-11)
        using (var afterApproved = await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimates"))
        {
            Assert.Equal(HttpStatusCode.Conflict, afterApproved.StatusCode);
        }

        _ = dispatcher;
        _ = customer;
    }

    [PostgresFact]
    public async Task Expired_estimate_version_cannot_be_approved_or_rejected_and_requires_new_version()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "G92-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "G9Model2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-G92-" + tag);
        var technicianId = await harness.CreateUserAsync("g92tech-" + tag, "Technician");
        var customerName = "g92cust-" + tag;
        var customerUserId = await harness.CreateUserAsync(customerName, "Customer");
        await harness.ExecuteSqlAsync(
            $"INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES ('{customerId}', '{customerUserId}', NULL, now())");
        using var customer = await harness.SignInAsync(customerName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "G9 expired request " + tag, "g92-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "g92-order-" + tag);
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "G9 fault", laborCost = 0m, partsCost = 0m });

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

        // Version 1 with valid_until = today, then backdate it in the DB to simulate expiry
        Guid expiredId;
        using (var created = await PostAsync(harness, $"/api/v1/work-orders/{workOrderId}/estimates",
                   new { currency = "EUR", taxRate = 19m, validUntil = today }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            expiredId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var item = await PostAsync(harness, $"/api/v1/estimates/{expiredId}/items",
                   new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m }))
        {
            Assert.Equal(HttpStatusCode.OK, item.StatusCode);
        }

        using (var readBack = await harness.Admin.GetAsync($"/api/v1/estimates/{expiredId}"))
        {
            using var document = JsonDocument.Parse(await readBack.Content.ReadAsStringAsync());
            Assert.Equal(19m, document.RootElement.GetProperty("taxAmount").GetDecimal());
            Assert.Equal(119m, document.RootElement.GetProperty("totalWithTax").GetDecimal());
        }

        using (var submitted = await PostAsync(harness, $"/api/v1/estimates/{expiredId}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        }

        // valid_until is frozen at submit
        using (var terms = await PutAsync(harness.Admin, $"/api/v1/estimates/{expiredId}/terms",
                   new { taxRate = 19m, validUntil = today.AddDays(10) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, terms.StatusCode);
        }

        await harness.ExecuteSqlAsync(
            $"UPDATE estimates SET valid_until = '{(today.AddDays(-1)).ToString("yyyy-MM-dd")}' WHERE id = '{expiredId}'");

        using (var approveExpired = await PostAsync(customer, $"/api/v1/estimates/{expiredId}/approve"))
        {
            Assert.Equal(HttpStatusCode.Conflict, approveExpired.StatusCode);
            Assert.Contains("ESTIMATE_EXPIRED", await approveExpired.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using (var rejectExpired = await PostAsync(customer, $"/api/v1/estimates/{expiredId}/reject", new { reason = "Too late" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, rejectExpired.StatusCode);
            Assert.Contains("ESTIMATE_EXPIRED", await rejectExpired.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal("PendingApproval", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM estimates WHERE id = '{expiredId}'"));
        Assert.Equal("AwaitingApproval", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));

        // The customer rejects the expired version is impossible; the technician replaces it with a new version
        // (a new version is created from DRAFT/PENDING/REJECTED while the order is AwaitingApproval)
        // Expired pending version: reject via domain is blocked, so create a new version directly.
        Guid replacementId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimates",
                   new { currency = "EUR", taxRate = 19m, validUntil = today.AddDays(30) }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            replacementId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(2, document.RootElement.GetProperty("version").GetInt32());
        }

        using (var item = await PostAsync(harness.Admin, $"/api/v1/estimates/{replacementId}/items",
                   new { kind = "Labor", description = "Work", quantity = 1m, unitPrice = 100m }))
        {
            Assert.Equal(HttpStatusCode.OK, item.StatusCode);
        }

        using (var submitted = await PostAsync(harness.Admin, $"/api/v1/estimates/{replacementId}/submit"))
        {
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        }

        using (var approved = await PostAsync(customer, $"/api/v1/estimates/{replacementId}/approve"))
        {
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            using var document = JsonDocument.Parse(await approved.Content.ReadAsStringAsync());
            Assert.Equal("Approved", document.RootElement.GetProperty("status").GetString());
        }

        var orderCostText = await ScalarStringAsync(harness.ConnectionString,
            $"SELECT labor_cost::text || '|' || parts_cost::text || '|' || status FROM work_orders WHERE id = '{workOrderId}'");
        Assert.True(orderCostText == "100.00|0.00|Approved", $"DB work order: {orderCostText}");
    }

    [PostgresFact]
    public async Task Estimate_g9_database_constraints_reject_invalid_rows()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "G93-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "G9Model3-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-G93-" + tag);
        var technicianId = await harness.CreateUserAsync("g93tech-" + tag, "Technician");
        var requestId = await CreateRequestAsync(harness, customerId, assetId, "G9 db request " + tag, "g93-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "g93-order-" + tag);

        // currency outside the allowlist
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 1, 'Draft', 0, 0, 0, 0, 'CHF', 0, 0, 0, '', now())
             """));
        // tax rate out of range
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 1, 'Draft', 100, 0, 0, 100, 'EUR', 101, 101, 201, '', now())
             """));
        // tax amount inconsistent with total * tax_rate
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 1, 'Draft', 100, 0, 0, 100, 'EUR', 19, 18.99, 118.99, '', now())
             """));
        // total_with_tax inconsistent with total + tax_amount
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 1, 'Draft', 100, 0, 0, 100, 'EUR', 19, 19, 120, '', now())
             """));
        // a consistent row is accepted
        Assert.Equal(string.Empty, await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO estimates (id, work_order_id, version, status, labor_total, parts_total, extra_total, total, currency, tax_rate, tax_amount, total_with_tax, rejection_reason, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 1, 'Draft', 100, 0, 0, 100, 'EUR', 19, 19, 119, '', now())
             """));
    }

    private static async Task<HttpResponseMessage> PutAsync(G5HttpSession session, string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json")
        };
        return await session.SendAsync(request);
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

    private static Task<HttpResponseMessage> PostAsync(G5HttpHarness harness, string path, object? body = null) =>
        PostAsync(harness.Admin, path, body);

    private static Task<HttpResponseMessage> PostAsync(G5HttpSession session, string path, object? body = null) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));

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
             VALUES ('{customerId}', '{harness.BranchId}', 'G9 Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'G9 Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'G9 Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
