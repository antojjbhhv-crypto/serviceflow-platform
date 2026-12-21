using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5HomeBranchTests
{
    [PostgresFact]
    public async Task Customer_home_branch_has_single_source_for_customer_contact_and_service_request()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchB = await CreateBranchAsync(harness, "B-" + tag[..8]);
        var connectionString = harness.ConnectionString;

        var dispatcherName = "g5-home-dispatcher-" + tag;
        var dispatcherId = await harness.CreateUserAsync(dispatcherName, "Dispatcher", grantBranchAccess: false);
        await SetUserHomeBranchAsync(harness, dispatcherId, branchB);
        await GrantBranchAccessAsync(harness, dispatcherId, branchB);

        using var dispatcher = await harness.SignInAsync(dispatcherName);

        var customerName = "G5 Single Source " + tag;
        var customerBody = JsonSerializer.Serialize(new
        {
            name = customerName,
            contactPerson = "Owner",
            phone = "+7-000-000-00-00",
            email = $"single-source-{tag}@example.test",
            address = "Single source address",
            branchId = harness.BranchId
        });

        Guid customerId;

        using (var created = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", customerBody, "g5-home-source-customer-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(branchB, document.RootElement.GetProperty("branchId").GetGuid());
        }

        Assert.Equal(
            branchB,
            await GuidAsync(connectionString, $"SELECT branch_id FROM customers WHERE id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{dispatcherId}' AND endpoint = '/api/v1/customers'"));

        await GrantBranchAccessAsync(harness, harness.AdminUserId, branchB);

        var contactBody = JsonSerializer.Serialize(new
        {
            fullName = "Contact " + tag,
            email = $"contact-{tag}@example.test",
            phone = "+7-100-000-00-00",
            position = "Engineer",
            isPrimary = true,
            branchId = harness.BranchId
        });

        Guid contactId;

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/contacts", contactBody, "g5-home-source-contact-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            contactId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(customerId, document.RootElement.GetProperty("customerId").GetGuid());
        }

        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM customer_contacts WHERE id = '{contactId}' AND customer_id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{harness.AdminUserId}' AND endpoint = '/api/v1/customers/{customerId}/contacts'"));

        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Laptop', 'Acme', 'L1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'Customer site', '', 'ACTIVE', now());
             """);

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Single source service request",
            priority = "High",
            branchId = harness.BranchId
        });

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", requestBody, "g5-home-source-request-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM service_requests WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{harness.AdminUserId}' AND endpoint = '/api/v1/service-requests'"));

        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                "SELECT count(*)::int FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'customers' AND column_name = 'branch_id'"));
        Assert.Equal(
            0,
            await CountAsync(
                connectionString,
                "SELECT count(*)::int FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'customer_contacts' AND column_name = 'branch_id'"));
        Assert.Equal(
            0,
            await CountAsync(
                connectionString,
                "SELECT count(*)::int FROM information_schema.tables WHERE table_schema = 'public' AND table_name LIKE 'customer%branch%'"));
    }

    [PostgresFact]
    public async Task Branch_commands_resolve_branch_from_source_ignoring_body_branch_id()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchB = await CreateBranchAsync(harness, "B-" + tag[..8]);
        var connectionString = harness.ConnectionString;

        var dispatcherName = "g5-branch-source-dispatcher-" + tag;
        var dispatcherId = await harness.CreateUserAsync(dispatcherName, "Dispatcher", grantBranchAccess: false);
        await SetUserHomeBranchAsync(harness, dispatcherId, branchB);
        await GrantBranchAccessAsync(harness, dispatcherId, branchB);

        using var dispatcher = await harness.SignInAsync(dispatcherName);

        var customerBody = JsonSerializer.Serialize(new
        {
            name = "G5 Body Branch Customer " + tag,
            contactPerson = "Owner",
            phone = "+7-000-000-00-01",
            email = $"body-branch-{tag}@example.test",
            address = "Body branch address",
            branchId = harness.BranchId
        });

        const string customerKey = "g5-body-branch-customer-0001";
        var customerKeyHash = IdempotencyKey.ComputeHash(customerKey);
        var customerLockWithBodyBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch, dispatcherId, harness.BranchId, "POST", "/api/v1/customers", customerKeyHash);
        var customerLockWithHomeBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch, dispatcherId, branchB, "POST", "/api/v1/customers", customerKeyHash);

        var customerId = Guid.Empty;

        await WithAdvisoryLockAsync(connectionString, customerLockWithBodyBranch, async () =>
        {
            using var created = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                "/api/v1/customers", customerBody, customerKey));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(branchB, document.RootElement.GetProperty("branchId").GetGuid());
        });

        Assert.Equal(
            branchB,
            await GuidAsync(connectionString, $"SELECT branch_id FROM customers WHERE id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{dispatcherId}' AND endpoint = '/api/v1/customers'"));

        const string busyKey = "g5-body-branch-customer-0002";
        var busyLockWithHomeBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch, dispatcherId, branchB, "POST", "/api/v1/customers", IdempotencyKey.ComputeHash(busyKey));

        await WithAdvisoryLockAsync(connectionString, busyLockWithHomeBranch, async () =>
        {
            using var busy = await dispatcher.SendAsync(G5HttpSession.CreatePost(
                "/api/v1/customers", customerBody, busyKey));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
            Assert.Equal("idempotency_key_busy", await G5HttpRequestValidationTests.ReadErrorCodeAsync(busy));
        });

        Assert.Equal(
            1,
            await CountAsync(connectionString, $"SELECT count(*)::int FROM customers WHERE id = '{customerId}'"));
        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM client_idempotency_records WHERE user_id = '{dispatcherId}'"));

        var contactActorName = "g5-branch-source-contact-" + tag;
        var contactActorId = await harness.CreateUserAsync(contactActorName, "Dispatcher", grantBranchAccess: true);
        await GrantBranchAccessAsync(harness, contactActorId, branchB);
        using var contactActor = await harness.SignInAsync(contactActorName);

        var contactBody = JsonSerializer.Serialize(new
        {
            fullName = "Body Branch Contact " + tag,
            email = $"contact-body-{tag}@example.test",
            phone = "+7-100-000-00-01",
            position = "Owner",
            isPrimary = false,
            branchId = harness.BranchId
        });

        var contactEndpoint = $"/api/v1/customers/{customerId}/contacts";
        const string contactKey = "g5-body-branch-contact-0001";
        var contactKeyHash = IdempotencyKey.ComputeHash(contactKey);
        var contactLockWithBodyBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch, contactActorId, harness.BranchId, "POST", contactEndpoint, contactKeyHash);
        var contactLockWithParentBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch, contactActorId, branchB, "POST", contactEndpoint, contactKeyHash);

        await WithAdvisoryLockAsync(connectionString, contactLockWithBodyBranch, async () =>
        {
            using var created = await contactActor.SendAsync(G5HttpSession.CreatePost(contactEndpoint, contactBody, contactKey));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        });

        const string contactBusyKey = "g5-body-branch-contact-0002";
        var contactBusyLockWithParentBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            contactActorId,
            branchB,
            "POST",
            contactEndpoint,
            IdempotencyKey.ComputeHash(contactBusyKey));

        await WithAdvisoryLockAsync(connectionString, contactBusyLockWithParentBranch, async () =>
        {
            using var busy = await contactActor.SendAsync(G5HttpSession.CreatePost(contactEndpoint, contactBody, contactBusyKey));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
            Assert.Equal("idempotency_key_busy", await G5HttpRequestValidationTests.ReadErrorCodeAsync(busy));
        });

        Assert.Equal(
            1,
            await CountAsync(connectionString, $"SELECT count(*)::int FROM customer_contacts WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{contactActorId}' AND endpoint = '{contactEndpoint}'"));

        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Laptop', 'Acme', 'L1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'Customer site', '', 'ACTIVE', now());
             """);

        await GrantBranchAccessAsync(harness, harness.AdminUserId, branchB);

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Body branch service request",
            priority = "High",
            branchId = harness.BranchId
        });

        const string requestKey = "g5-body-branch-request-0001";
        var requestLockWithBodyBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            harness.AdminUserId,
            harness.BranchId,
            "POST",
            "/api/v1/service-requests",
            IdempotencyKey.ComputeHash(requestKey));

        await WithAdvisoryLockAsync(connectionString, requestLockWithBodyBranch, async () =>
        {
            using var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                "/api/v1/service-requests", requestBody, requestKey));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        });

        const string requestBusyKey = "g5-body-branch-request-0002";
        var requestBusyLockWithCustomerBranch = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            harness.AdminUserId,
            branchB,
            "POST",
            "/api/v1/service-requests",
            IdempotencyKey.ComputeHash(requestBusyKey));

        await WithAdvisoryLockAsync(connectionString, requestBusyLockWithCustomerBranch, async () =>
        {
            using var busy = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                "/api/v1/service-requests", requestBody, requestBusyKey));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
            Assert.Equal("idempotency_key_busy", await G5HttpRequestValidationTests.ReadErrorCodeAsync(busy));
        });

        Assert.Equal(
            1,
            await CountAsync(connectionString, $"SELECT count(*)::int FROM service_requests WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM service_requests WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            branchB,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{harness.AdminUserId}' AND endpoint = '/api/v1/service-requests'"));
    }

    [PostgresFact]
    public async Task Customer_branch_is_immutable_and_contact_uses_fixed_parent_branch()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchB = await CreateBranchAsync(harness, "B-" + tag[..8]);
        var connectionString = harness.ConnectionString;

        Guid customerId;

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(tag),
                   "g5-immutable-customer-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        var moveBody = JsonSerializer.Serialize(new
        {
            name = "G5 Moved Customer " + tag,
            contactPerson = "Owner",
            phone = "+7-000-000-00-02",
            email = $"moved-{tag}@example.test",
            address = "Moved address",
            branchId = branchB
        });

        using (var attempt = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/customers/{customerId}"))
        {
            attempt.Content = new StringContent(moveBody, Encoding.UTF8, "application/json");
            using var response = await harness.Admin.SendAsync(attempt);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        Assert.Equal(
            harness.BranchId,
            await GuidAsync(connectionString, $"SELECT branch_id FROM customers WHERE id = '{customerId}'"));
        Assert.Equal(
            0,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM audit_logs WHERE entity_id = '{customerId}' AND action = 'customer.updated'"));

        var directUpdate = await Assert.ThrowsAsync<PostgresException>(() => harness.ExecuteSqlAsync(
            $"UPDATE customers SET branch_id = '{branchB}' WHERE id = '{customerId}'"));
        Assert.Equal("55000", directUpdate.SqlState);
        Assert.Contains("immutable", directUpdate.MessageText, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(
            harness.BranchId,
            await GuidAsync(connectionString, $"SELECT branch_id FROM customers WHERE id = '{customerId}'"));

        var keepBody = JsonSerializer.Serialize(new
        {
            name = "G5 Same Branch Customer " + tag,
            contactPerson = "Owner",
            phone = "+7-000-000-00-03",
            email = $"same-{tag}@example.test",
            address = "Same branch address",
            branchId = harness.BranchId
        });

        using (var keep = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/customers/{customerId}"))
        {
            keep.Content = new StringContent(keepBody, Encoding.UTF8, "application/json");
            using var response = await harness.Admin.SendAsync(keep);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(
            harness.BranchId,
            await GuidAsync(connectionString, $"SELECT branch_id FROM customers WHERE id = '{customerId}'"));

        var actorName = "g5-immutable-contact-actor-" + tag;
        var actorId = await harness.CreateUserAsync(actorName, "Dispatcher", grantBranchAccess: false);
        await SetUserHomeBranchAsync(harness, actorId, branchB);
        await GrantBranchAccessAsync(harness, actorId, harness.BranchId);

        using var actor = await harness.SignInAsync(actorName);

        var contactBody = JsonSerializer.Serialize(new
        {
            fullName = "Fixed Branch Contact " + tag,
            email = $"fixed-{tag}@example.test",
            phone = "+7-100-000-00-02",
            position = "CTO",
            isPrimary = true
        });

        const string contactKey = "g5-immutable-contact-0001";
        var contactEndpoint = $"/api/v1/customers/{customerId}/contacts";

        using (var created = await actor.SendAsync(G5HttpSession.CreatePost(contactEndpoint, contactBody, contactKey)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using (var replay = await actor.SendAsync(G5HttpSession.CreatePost(contactEndpoint, contactBody, contactKey)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        Assert.Equal(
            1,
            await CountAsync(connectionString, $"SELECT count(*)::int FROM customer_contacts WHERE customer_id = '{customerId}'"));
        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM client_idempotency_records WHERE user_id = '{actorId}' AND endpoint = '{contactEndpoint}'"));
        Assert.Equal(
            harness.BranchId,
            await GuidAsync(
                connectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{actorId}' AND endpoint = '{contactEndpoint}'"));
        Assert.Equal(branchB, await GuidAsync(connectionString, $"SELECT branch_id FROM users WHERE id = '{actorId}'"));
    }

    [PostgresFact]
    public async Task Customer_contact_endpoint_is_not_mapped_in_production_even_with_flag_enabled()
    {
        await using var harness = await G5HttpHarness.CreateAsync(
            environmentName: "Production",
            enableCustomerContactEndpoint: true);

        await AssertContactEndpointNotMappedAsync(harness, "production-flag-true");
    }

    [PostgresFact]
    public async Task Customer_contact_endpoint_is_not_mapped_in_production_with_flag_disabled()
    {
        await using var harness = await G5HttpHarness.CreateAsync(
            environmentName: "Production",
            enableCustomerContactEndpoint: false);

        await AssertContactEndpointNotMappedAsync(harness, "production-flag-false");
    }

    [PostgresFact]
    public async Task Customer_contact_endpoint_is_not_mapped_in_g5testing_when_flag_is_disabled()
    {
        await using var harness = await G5HttpHarness.CreateAsync(
            environmentName: "G5Testing",
            enableCustomerContactEndpoint: false);

        await AssertContactEndpointNotMappedAsync(harness, "g5testing-flag-false");
    }

    [PostgresFact]
    public async Task Customer_contact_endpoint_is_mapped_in_g5testing_when_flag_is_enabled()
    {
        await using var harness = await G5HttpHarness.CreateAsync(
            environmentName: "G5Testing",
            enableCustomerContactEndpoint: true);
        var tag = G5HttpRequestValidationTests.NewTag();
        var connectionString = harness.ConnectionString;
        var customerId = await CreateCustomerAsync(harness, tag, "g5-contact-gate-enabled-customer-0001");
        var contactEndpoint = $"/api/v1/customers/{customerId}/contacts";

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   contactEndpoint, ContactBody(tag), "g5-contact-gate-enabled-request-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        Assert.Equal(1, await harness.CountAsync("customer_contacts"));
        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM client_idempotency_records WHERE endpoint IN ('/api/v1/customers/{customerId}/contacts', '/api/v1/customers/{{id}}/contacts')"));
    }

    private static async Task AssertContactEndpointNotMappedAsync(G5HttpHarness harness, string label)
    {
        var tag = G5HttpRequestValidationTests.NewTag();
        var connectionString = harness.ConnectionString;
        var customerId = await CreateCustomerAsync(harness, tag, $"g5-contact-gate-customer-{label}-0001");
        var contactEndpoint = $"/api/v1/customers/{customerId}/contacts";

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   contactEndpoint, ContactBody(tag), $"g5-contact-gate-request-{label}-0001")))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var me = await harness.Admin.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        Assert.Equal(0, await harness.CountAsync("customer_contacts"));
        Assert.Equal(
            0,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM client_idempotency_records WHERE endpoint IN ('/api/v1/customers/{customerId}/contacts', '/api/v1/customers/{{id}}/contacts')"));
    }

    private static async Task<Guid> CreateCustomerAsync(G5HttpHarness harness, string tag, string key)
    {
        using var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/customers",
            G5HttpRequestValidationTests.CustomerBody(tag),
            key));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static string ContactBody(string tag) => JsonSerializer.Serialize(new
    {
        fullName = "Gated Contact " + tag,
        email = $"gated-{tag}@example.test",
        phone = "+7-100-000-00-03",
        position = "Owner",
        isPrimary = true
    });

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

    private static async Task WithAdvisoryLockAsync(string connectionString, long lockKey, Func<Task> action)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var acquire = new NpgsqlCommand("SELECT pg_advisory_lock(@key)", connection))
        {
            acquire.Parameters.AddWithValue("key", lockKey);
            await acquire.ExecuteNonQueryAsync();
        }

        try
        {
            await action();
        }
        finally
        {
            await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
            release.Parameters.AddWithValue("key", lockKey);
            await release.ExecuteNonQueryAsync();
        }
    }

    private static async Task<Guid> GuidAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (Guid)(await command.ExecuteScalarAsync() ?? Guid.Empty);
    }

    private static async Task<int> CountAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }
}
