using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ServiceFlow.Application.Operations;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class ServiceRequestS3IntegrationTests
{
    [PostgresFact]
    public async Task Request_and_work_order_numbers_follow_G14_format_and_are_sequential()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S3-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-S3-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-S3-" + tag);

        var first = await CreateRequestAsync(harness, customerId, assetId, "First request " + tag, "s3-first-" + tag);
        var second = await CreateRequestAsync(harness, customerId, assetId, "Second request " + tag, "s3-second-" + tag);

        var year = DateTime.UtcNow.Year;
        Assert.Matches(@"^SR-\d{4}-\d{6}$", first.Number);
        Assert.Matches(@"^SR-\d{4}-\d{6}$", second.Number);
        Assert.Equal($"SR-{year:0000}-", first.Number[..8]);
        Assert.Equal(1, int.Parse(first.Number[8..]));
        Assert.Equal(2, int.Parse(second.Number[8..]));

        using (var response = await harness.Admin.GetAsync($"/api/v1/requests?search={first.Number}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(1, document.RootElement.GetArrayLength());
            Assert.Equal(first.Id, document.RootElement[0].GetProperty("id").GetGuid());
        }

        using (var response = await harness.Admin.GetAsync($"/api/v1/requests?search={Uri.EscapeDataString("Second request " + tag)}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(1, document.RootElement.GetArrayLength());
            Assert.Equal(second.Id, document.RootElement[0].GetProperty("id").GetGuid());
        }

        using (var response = await harness.Admin.GetAsync($"/api/v1/requests?search=NO-SUCH-{tag}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(0, document.RootElement.GetArrayLength());
        }

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{first.Id}/triage",
                   "{}",
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
        }

        var technicianId = await SeedTechnicianAsync(harness, tag);
        Guid workOrderId;
        using (var order = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/work-orders",
                   JsonSerializer.Serialize(new { serviceRequestId = first.Id, technicianId }),
                   "s3-order-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, order.StatusCode);
            using var document = JsonDocument.Parse(await order.Content.ReadAsStringAsync());
            var root = document.RootElement;
            workOrderId = root.GetProperty("id").GetGuid();
            var number = root.GetProperty("number").GetString()!;
            Assert.Matches(@"^WO-\d{4}-\d{6}$", number);
            Assert.Equal($"WO-{year:0000}-000001", number);
            Assert.Equal(first.Number, root.GetProperty("requestNumber").GetString());
        }

        Assert.Equal(
            "2",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT last_value::text FROM business_number_sequences WHERE entity_kind = 'SR' AND year = {year}"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT last_value::text FROM business_number_sequences WHERE entity_kind = 'WO' AND year = {year}"));

        using var verification = harness.Services.CreateScope();
        var context = verification.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
        var stored = await context.ServiceRequests.AsNoTracking().SingleAsync(item => item.Id == first.Id);
        Assert.Equal(first.Number, stored.Number);

        _ = workOrderId;
    }

    [PostgresFact]
    public async Task Concurrent_allocations_return_unique_sequential_numbers()
    {
        var year = DateTime.UtcNow.Year;
        var database = await DisposablePostgresDatabase.CreateAsync();
        await using var _ = database;
        await using (var setup = database.CreateContext())
        {
            await setup.Database.MigrateAsync();
        }

        var numbers = new System.Collections.Concurrent.ConcurrentBag<string>();
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            await using var context = database.CreateContext();
            var repository = new OperationsRepository(context);
            var sequence = await repository.AllocateBusinessNumberAsync("SR", year, CancellationToken.None);
            numbers.Add($"SR-{year:0000}-{sequence:000000}");
        })).ToArray();

        await Task.WhenAll(tasks);

        var ordered = numbers.OrderBy(item => item).ToArray();
        Assert.Equal(8, ordered.Length);
        Assert.Equal(8, ordered.Distinct().Count());
        Assert.Equal($"SR-{year:0000}-000001", ordered[0]);
        Assert.Equal($"SR-{year:0000}-000008", ordered[^1]);
    }

    [PostgresFact]
    public async Task Reject_requires_triaged_status_and_mandatory_reason_and_is_audited()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S3-RCAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-R-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-R-" + tag);

        var request = await CreateRequestAsync(harness, customerId, assetId, "Reject me " + tag, "s3-reject-" + tag);

        using (var response = await PostRejectAsync(harness, request.Id, "Reason before triage"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{request.Id}/triage",
                   "{}",
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
        }

        using (var blank = await PostRejectAsync(harness, request.Id, "   "))
        {
            Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        }

        using (var tooLong = await PostRejectAsync(harness, request.Id, new string('r', 1001)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        }

        var dispatcherName = "s3-dispatcher-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);

        using (var response = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{request.Id}/reject",
                   JsonSerializer.Serialize(new { reason = "Duplicate of another request" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Rejected", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM audit_logs WHERE action = 'request.rejected' AND entity_id = '{request.Id}' AND details LIKE '%Duplicate of another request%'"));
        Assert.Equal(
            "Rejected",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT payload->>'status' FROM outbox_events WHERE type = 'ServiceRequestStatusChanged' AND payload->>'requestId' = '{request.Id}' ORDER BY occurred_at DESC LIMIT 1"));

        using (var again = await PostRejectAsync(harness, request.Id, "Second reject"))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Close_and_reopen_require_reasons_and_keep_the_business_number()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "S3-CCAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-C-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-C-" + tag);

        var request = await CreateRequestAsync(harness, customerId, assetId, "Close me " + tag, "s3-close-" + tag);

        using (var early = await PostReasonAsync(harness, $"/api/v1/requests/{request.Id}/close", "Too early"))
        {
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        }

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{request.Id}/triage", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
        }

        using (var reject = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{request.Id}/reject",
                   JsonSerializer.Serialize(new { reason = "Not eligible for repair" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        }

        using (var earlyReopen = await PostReasonAsync(harness, $"/api/v1/requests/{request.Id}/reopen", "Not closed"))
        {
            Assert.Equal(HttpStatusCode.Conflict, earlyReopen.StatusCode);
        }

        // Closed state is reached through the work order lifecycle in this baseline;
        // the direct SQL transition mirrors the terminal state required for reopen tests.
        await harness.ExecuteSqlAsync(
            $"""
             UPDATE service_requests
             SET status = 'Closed', closed_at = now(), closed_reason = 'Closed for reopen test'
             WHERE id = '{request.Id}'
             """);

        using (var blank = await PostReasonAsync(harness, $"/api/v1/requests/{request.Id}/reopen", "   "))
        {
            Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        }

        using (var reopen = await PostReasonAsync(harness, $"/api/v1/requests/{request.Id}/reopen", "Customer asked to reopen"))
        {
            Assert.Equal(HttpStatusCode.OK, reopen.StatusCode);
            using var document = JsonDocument.Parse(await reopen.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.Equal("Triaged", root.GetProperty("status").GetString());
            Assert.Equal(request.Number, root.GetProperty("number").GetString());
            Assert.Equal("Customer asked to reopen", root.GetProperty("reopenedReason").GetString());
            Assert.Equal(string.Empty, root.GetProperty("closedReason").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("closedAt").ValueKind);
        }

        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM audit_logs WHERE action = 'request.reopened' AND entity_id = '{request.Id}' AND details LIKE '%Customer asked to reopen%'"));
        Assert.Equal(
            "1",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM service_requests WHERE id = '{request.Id}' AND number = '{request.Number}'"));
    }

    [PostgresFact]
    public async Task Create_request_with_contact_requires_an_active_contact_of_the_same_customer()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var otherCustomerId = await SeedCustomerAsync(harness, tag + "x");
        var categoryId = await InsertCategoryAsync(harness, "S3-TCAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "Model-T-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-T-" + tag);
        var activeContactId = await SeedContactAsync(harness, customerId, "Active Contact " + tag, "ACTIVE");
        var inactiveContactId = await SeedContactAsync(harness, customerId, "Inactive Contact " + tag, "INACTIVE");
        var foreignContactId = await SeedContactAsync(harness, otherCustomerId, "Foreign Contact " + tag, "ACTIVE");

        using (var missing = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   JsonSerializer.Serialize(new
                   {
                       customerId,
                       assetId,
                       description = "Unknown contact " + tag,
                       priority = "Normal",
                       customerContactId = Guid.NewGuid()
                   }),
                   "s3-contact-missing-" + tag)))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        using (var foreign = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   JsonSerializer.Serialize(new
                   {
                       customerId,
                       assetId,
                       description = "Foreign contact " + tag,
                       priority = "Normal",
                       customerContactId = foreignContactId
                   }),
                   "s3-contact-foreign-" + tag)))
        {
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }

        using (var inactive = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   JsonSerializer.Serialize(new
                   {
                       customerId,
                       assetId,
                       description = "Inactive contact " + tag,
                       priority = "Normal",
                       customerContactId = inactiveContactId
                   }),
                   "s3-contact-inactive-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode);
        }

        Assert.Equal(
            "0",
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT count(*)::text FROM service_requests WHERE customer_id = '{customerId}'"));

        var created = await CreateRequestAsync(
            harness, customerId, assetId, "With contact " + tag, "s3-contact-ok-" + tag, activeContactId);
        Assert.Matches(@"^SR-\d{4}-\d{6}$", created.Number);

        Assert.Equal(
            activeContactId.ToString(),
            await ScalarStringAsync(
                harness.ConnectionString,
                $"SELECT customer_contact_id::text FROM service_requests WHERE id = '{created.Id}'"));

        using (var list = await harness.Admin.GetAsync($"/api/v1/requests?search={Uri.EscapeDataString("With contact " + tag)}"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.Equal(1, document.RootElement.GetArrayLength());
            Assert.Equal(
                activeContactId,
                document.RootElement[0].GetProperty("customerContactId").GetGuid());
            Assert.Equal(JsonValueKind.Null, document.RootElement[0].GetProperty("closedAt").ValueKind);
        }
    }

    private static Task<HttpResponseMessage> PostReasonAsync(
        G5HttpHarness harness,
        string path,
        string reason) =>
        harness.Admin.SendAsync(G5HttpSession.CreatePost(
            path,
            JsonSerializer.Serialize(new { reason }),
            key: null));

    private static async Task<Guid> SeedContactAsync(
        G5HttpHarness harness,
        Guid customerId,
        string fullName,
        string status)
    {
        var contactId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customer_contacts (id, customer_id, full_name, email, phone, position, is_primary, status, created_at)
             VALUES ('{contactId}', '{customerId}', '{fullName}', '{contactId:N}@test', '+1', 'Contact', false, '{status}', now())
             """);
        return contactId;
    }

    private static async Task<(Guid Id, string Number)> CreateRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId,
        string description,
        string key,
        Guid? customerContactId = null)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/requests",
            JsonSerializer.Serialize(new { customerId, assetId, description, priority = "Normal", customerContactId }),
            key));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        return (root.GetProperty("id").GetGuid(), root.GetProperty("number").GetString()!);
    }

    private static Task<HttpResponseMessage> PostRejectAsync(G5HttpHarness harness, Guid requestId, string reason) =>
        harness.Admin.SendAsync(G5HttpSession.CreatePost(
            $"/api/v1/requests/{requestId}/reject",
            JsonSerializer.Serialize(new { reason }),
            key: null));

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'S3 Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'S3 Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'S3 Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static async Task<Guid> SeedTechnicianAsync(G5HttpHarness harness, string tag)
    {
        var technicianId = Guid.NewGuid();
        var roleId = await ScalarGuidAsync(
            harness.ConnectionString,
            "SELECT id FROM roles WHERE code = 'TECHNICIAN' LIMIT 1");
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
             VALUES ('{technicianId}', '{harness.BranchId}', 's3tech-{unique}@test', 'S3TECH-{unique}@TEST',
                     's3tech-{unique}', 'S3TECH-{unique}', false, false, false, true, 0, 'S3 Tech {tag}', 'ACTIVE', now(), now());

             INSERT INTO user_roles (user_id, role_id) VALUES ('{technicianId}', '{roleId}');

             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ('{technicianId}', '{harness.BranchId}', NULL, now());
             """);
        return technicianId;
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static async Task<Guid> ScalarGuidAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (Guid)(await command.ExecuteScalarAsync() ?? Guid.Empty);
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];

}
