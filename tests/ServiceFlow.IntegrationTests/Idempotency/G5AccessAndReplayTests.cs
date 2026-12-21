using System.Data;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5AccessAndReplayTests
{
    [PostgresFact]
    public async Task Replay_stops_after_168_hours_even_if_cleanup_delays_beyond_192_hours()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-ttl-replay-000001");

        var first = await harness.ExecuteAsync(request);
        Assert.False(first.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await harness.ExpireRecordsAsync();

        var afterExpiry = await harness.ExecuteAsync(request);
        Assert.False(afterExpiry.Replayed);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var aged = new NpgsqlCommand(
                """
                UPDATE client_idempotency_records
                SET created_at = aged.created_at, expires_at = aged.created_at + interval '168 hours'
                FROM (SELECT clock_timestamp() - interval '193 hours' AS created_at) AS aged
                """,
                connection);
            Assert.Equal(1, await aged.ExecuteNonQueryAsync());
        }

        var delayedCleanup = await harness.ExecuteAsync(request);
        Assert.False(delayedCleanup.Replayed);
        Assert.Equal(before + 3, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var freshReplay = await harness.ExecuteAsync(request);
        Assert.True(freshReplay.Replayed);
        Assert.Equal(delayedCleanup.Body, freshReplay.Body);
        Assert.Equal(before + 3, await harness.CountCustomersAsync());
    }

    [PostgresFact]
    public async Task Retry_after_expired_record_creates_new_completed_record_and_next_request_replays()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-expired-retry-0001");
        var first = await harness.ExecuteAsync(request);
        Assert.False(first.Replayed);

        await harness.ExpireRecordsAsync();
        var retryBody = Encoding.UTF8.GetBytes("{\"retry\":true}");

        var second = await harness.ExecuteAsync(request, async context =>
        {
            var outcome = await harness.InsertCustomerAsync(context, "Retry after expiry");
            return outcome with { Body = retryBody };
        });

        Assert.False(second.Replayed);
        Assert.Equal(retryBody, second.Body);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var select = new NpgsqlCommand(
                "SELECT response_status, response_body, expires_at - created_at, created_at FROM client_idempotency_records",
                connection);
            await using var reader = await select.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(201, reader.GetInt32(0));
            Assert.Equal(retryBody, reader.GetFieldValue<byte[]>(1));
            Assert.Equal(TimeSpan.FromHours(168), reader.GetTimeSpan(2));
            Assert.True(reader.GetFieldValue<DateTimeOffset>(3) > DateTimeOffset.UtcNow.AddMinutes(-5));
        }

        var third = await harness.ExecuteAsync(request);
        Assert.True(third.Replayed);
        Assert.Equal(retryBody, third.Body);
        Assert.Equal(before + 2, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Access_scope_not_null_denies_branch_access()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-scope-access-0001", branchId: harness.BranchBId);

        await harness.ExecuteSqlAsync(
            $"UPDATE user_branch_access SET access_scope = 'SCOPED' WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchBId}'");

        var denied = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("branch_access_denied", denied.Code);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());

        await harness.ExecuteSqlAsync(
            $"UPDATE user_branch_access SET access_scope = NULL WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchBId}'");

        var ok = await harness.ExecuteAsync(request);
        Assert.False(ok.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Seed_primary_branch_access_row_is_required_for_post_customers()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        Assert.Equal(1, await CountAsync(
            harness.ConnectionString,
            $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchId}' AND access_scope IS NULL"));

        await harness.ExecuteSqlAsync(
            $"DELETE FROM user_branch_access WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchId}'");

        var request = harness.CreateRequest("g5-seed-access-0001");
        var denied = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("branch_access_denied", denied.Code);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());

        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ('{harness.UserId}', '{harness.BranchId}', NULL, now())
             """);

        var ok = await harness.ExecuteAsync(request);
        Assert.False(ok.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Minimal_authorization_role_branch_and_customer_membership()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        var noRoleUser = await CreateUserAsync(harness, null, harness.BranchId, grantBranchAccess: true, withMembership: false, null);
        var noRole = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest("g5-auth-no-role-0001", userId: noRoleUser)));
        Assert.Equal(403, noRole.StatusCode);
        Assert.Equal("role_forbidden", noRole.Code);

        var noAccessUser = await CreateUserAsync(harness, "ADMINISTRATOR", harness.BranchId, grantBranchAccess: false, withMembership: false, null);
        var noAccess = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest("g5-auth-no-access-01", userId: noAccessUser)));
        Assert.Equal(403, noAccess.StatusCode);
        Assert.Equal("branch_access_denied", noAccess.Code);

        var customerUser = await CreateUserAsync(harness, "CUSTOMER", null, grantBranchAccess: false, withMembership: false, null);
        var noMembership = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest(
                "g5-auth-no-customer-1",
                userId: customerUser,
                customerId: harness.CustomerId,
                endpoint: "/api/v1/service-requests",
                routeTemplate: "/api/v1/service-requests",
                allowCustomerMembership: true)));
        Assert.Equal(403, noMembership.StatusCode);
        Assert.Equal("customer_access_denied", noMembership.Code);

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Customer_membership_revocation_after_check_does_not_cancel_current_command()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var userId = await CreateUserAsync(harness, "CUSTOMER", null, grantBranchAccess: false, withMembership: true, harness.CustomerId);

        var request = harness.CreateRequest(
            "g5-membership-revoke-1",
            userId: userId,
            customerId: harness.CustomerId,
            endpoint: "/api/v1/service-requests",
            routeTemplate: "/api/v1/service-requests",
            allowCustomerMembership: true);

        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Membership revoked", branchId: harness.BranchId).ConfigureAwait(false);
        }));

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await using var connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            await using var delete = new NpgsqlCommand(
                "DELETE FROM customer_user_accounts WHERE customer_id = @customer_id AND user_id = @user_id",
                connection);
            delete.Parameters.AddWithValue("customer_id", harness.CustomerId);
            delete.Parameters.AddWithValue("user_id", userId);
            var deleteTask = delete.ExecuteNonQueryAsync();

            Assert.Equal(1, await deleteTask.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.False(g5Task.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(completed.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var next = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(harness.CreateRequest(
            "g5-membership-revoke-2",
            userId: userId,
            customerId: harness.CustomerId,
            endpoint: "/api/v1/service-requests",
            routeTemplate: "/api/v1/service-requests",
            allowCustomerMembership: true)));

        Assert.Equal(403, next.StatusCode);
        Assert.Equal("customer_access_denied", next.Code);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Customer_user_without_home_branch_uses_customer_branch_for_service_request()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var userId = await CreateUserAsync(harness, "CUSTOMER", null, grantBranchAccess: false, withMembership: true, harness.CustomerId);

        var request = harness.CreateRequest(
            "g5-null-home-branch-1",
            userId: userId,
            customerId: harness.CustomerId,
            endpoint: "/api/v1/service-requests",
            routeTemplate: "/api/v1/service-requests",
            allowCustomerMembership: true);

        var outcome = await harness.ExecuteAsync(request, async context =>
            await harness.InsertCustomerAsync(context, "Customer self-service", branchId: harness.BranchId));

        Assert.False(outcome.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using (var userBranch = new NpgsqlCommand("SELECT branch_id FROM users WHERE id = @id", connection))
            {
                userBranch.Parameters.AddWithValue("id", userId);
                Assert.Equal(DBNull.Value, await userBranch.ExecuteScalarAsync());
            }

            await using (var record = new NpgsqlCommand(
                             "SELECT branch_id FROM client_idempotency_records WHERE key_hash = @key_hash",
                             connection))
            {
                record.Parameters.AddWithValue("key_hash", request.KeyHash);
                Assert.Equal(harness.BranchId, (Guid)(await record.ExecuteScalarAsync() ?? Guid.Empty));
            }
        }
    }

    [PostgresFact]
    public async Task Inactive_branch_returns_409_branch_inactive_without_effects()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-inactive-branch-1", branchId: harness.BranchBId);

        await harness.ExecuteSqlAsync($"UPDATE branches SET is_active = false WHERE id = '{harness.BranchBId}'");

        var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
        Assert.Equal(409, exception.StatusCode);
        Assert.Equal("branch_inactive", exception.Code);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());

        await harness.ExecuteSqlAsync($"UPDATE branches SET is_active = true WHERE id = '{harness.BranchBId}'");

        var ok = await harness.ExecuteAsync(request);
        Assert.False(ok.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Pre_advisory_for_share_timeout_returns_503_concurrent_update()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-pre-advisory-timeout-1", branchId: harness.BranchBId);

        var stopwatch = Stopwatch.StartNew();

        await using (var locker = new NpgsqlConnection(harness.ConnectionString))
        {
            await locker.OpenAsync();
            await using var lockerTransaction = await locker.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var lockBranch = new NpgsqlCommand(
                             "SELECT id FROM branches WHERE id = @branch_id FOR UPDATE",
                             locker,
                             lockerTransaction))
            {
                lockBranch.Parameters.AddWithValue("branch_id", harness.BranchBId);
                await lockBranch.ExecuteScalarAsync();
            }

            var exception = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(request));
            stopwatch.Stop();

            Assert.Equal(503, exception.StatusCode);
            Assert.Equal("concurrent_update", exception.Code);
            Assert.Equal(1, exception.RetryAfterSeconds);
            Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(1.8), $"Elapsed {stopwatch.Elapsed}");

            await lockerTransaction.RollbackAsync();
        }

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());

        var ok = await harness.ExecuteAsync(request);
        Assert.False(ok.Replayed);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Service_request_uses_customer_branch_and_foreign_branch_customer_is_denied()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string customerKey = "g5-sr-customer-key-01";
        Guid customerId;

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, customerKey)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        var assetId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var otherCustomerId = Guid.NewGuid();
        var otherAssetId = Guid.NewGuid();

        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Server', 'Acme', 'M1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'HQ', '', 'ACTIVE', now());

             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ('{otherBranchId}', 'G5-HTTP-B', 'G5 HTTP B', 'UTC', true, now());

             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
             VALUES ('{otherCustomerId}', '{otherBranchId}', 'Foreign Customer', 'Owner', '+1', 'foreign@test', 'Addr', 'ACTIVE', now(), now());

             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{otherAssetId}', '{otherCustomerId}', NULL, 'Other Server', 'Acme', 'M2', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'B', '', 'ACTIVE', now());
             """);

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Server does not start",
            priority = "High"
        });

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", requestBody, "g5-sr-own-customer-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var select = new NpgsqlCommand(
                "SELECT branch_id FROM service_requests WHERE customer_id = @customer_id",
                connection);
            select.Parameters.AddWithValue("customer_id", customerId);
            Assert.Equal(harness.BranchId, (Guid)(await select.ExecuteScalarAsync() ?? Guid.Empty));
        }

        var recordsAfter = await harness.CountAsync("client_idempotency_records");

        var foreignBody = JsonSerializer.Serialize(new
        {
            customerId = otherCustomerId,
            assetId = otherAssetId,
            description = "Foreign branch request",
            priority = "Normal"
        });

        using (var denied = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", foreignBody, "g5-sr-foreign-customer1")))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Equal("branch_access_denied", await G5HttpRequestValidationTests.ReadErrorCodeAsync(denied));
            Assert.Null(denied.Headers.Location);
        }

        Assert.Equal(0, await harness.CountAsync($"service_requests WHERE customer_id = '{otherCustomerId}'"));
        Assert.Equal(recordsAfter, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Customer_user_without_home_branch_creates_service_request_in_customer_branch_via_http()
    {
        await using var harness = await G5HttpHarness.CreateAsync();

        var customerBody = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        Guid customerId;

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", customerBody, "g5-cust-user-e2e-001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Laptop', 'Acme', 'L1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'Customer site', '', 'ACTIVE', now());
             """);

        var userName = "g5-customer-user-" + Guid.NewGuid().ToString("N")[..8];
        var userId = await harness.CreateUserAsync(userName, "Customer", grantBranchAccess: false);
        await harness.ExecuteSqlAsync($"UPDATE users SET branch_id = NULL WHERE id = '{userId}'");
        await harness.ExecuteSqlAsync(
            $"INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES ('{customerId}', '{userId}', NULL, now())");

        using var session = await harness.SignInAsync(userName);
        const string serviceRequestKey = "g5-customer-sr-e2e-0001";

        var requestBody = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Customer self-service request",
            priority = "High"
        });

        using (var created = await session.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", requestBody, serviceRequestKey)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using (var replay = await session.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/service-requests", requestBody, serviceRequestKey)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using (var userBranch = new NpgsqlCommand("SELECT branch_id FROM users WHERE id = @id", connection))
        {
            userBranch.Parameters.AddWithValue("id", userId);
            Assert.Equal(DBNull.Value, await userBranch.ExecuteScalarAsync());
        }

        Guid customerBranch;
        await using (var customerBranchCommand = new NpgsqlCommand(
                         "SELECT branch_id FROM customers WHERE id = @id", connection))
        {
            customerBranchCommand.Parameters.AddWithValue("id", customerId);
            customerBranch = (Guid)(await customerBranchCommand.ExecuteScalarAsync() ?? Guid.Empty);
            Assert.Equal(harness.BranchId, customerBranch);
        }

        await using (var requestCommand = new NpgsqlCommand(
                         "SELECT branch_id FROM service_requests WHERE customer_id = @id", connection))
        {
            requestCommand.Parameters.AddWithValue("id", customerId);
            Assert.Equal(customerBranch, (Guid)(await requestCommand.ExecuteScalarAsync() ?? Guid.Empty));
        }

        await using (var countCommand = new NpgsqlCommand(
                         "SELECT count(*)::int FROM service_requests WHERE customer_id = @id", connection))
        {
            countCommand.Parameters.AddWithValue("id", customerId);
            Assert.Equal(1, (int)(await countCommand.ExecuteScalarAsync() ?? 0));
        }

        await using (var recordCommand = new NpgsqlCommand(
                         "SELECT user_id, branch_id FROM client_idempotency_records WHERE key_hash = @key_hash",
                         connection))
        {
            recordCommand.Parameters.AddWithValue("key_hash", IdempotencyKey.ComputeHash(serviceRequestKey));
            await using var reader = await recordCommand.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(userId, reader.GetGuid(0));
            Assert.Equal(customerBranch, reader.GetGuid(1));
        }
    }

    private static async Task<Guid> CreateUserAsync(
        G5Harness harness,
        string? roleCode,
        Guid? branchId,
        bool grantBranchAccess,
        bool withMembership,
        Guid? membershipCustomerId)
    {
        var userId = Guid.NewGuid();
        var unique = Guid.NewGuid().ToString("N")[..12];
        Guid? roleId = null;

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        if (roleCode is not null)
        {
            await using (var lookup = new NpgsqlCommand("SELECT id FROM roles WHERE code = @code", connection))
            {
                lookup.Parameters.AddWithValue("code", roleCode);
                var existing = await lookup.ExecuteScalarAsync();
                if (existing is Guid existingId)
                {
                    roleId = existingId;
                }
            }

            if (roleId is null)
            {
                roleId = Guid.NewGuid();
                await using var role = new NpgsqlCommand(
                    "INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp) VALUES (@id, @code, @name, @normalized, @stamp)",
                    connection);
                role.Parameters.AddWithValue("id", roleId.Value);
                role.Parameters.AddWithValue("code", roleCode);
                role.Parameters.AddWithValue("name", roleCode == "CUSTOMER" ? "Customer" : roleCode);
                role.Parameters.AddWithValue("normalized", roleCode.ToUpperInvariant());
                role.Parameters.AddWithValue("stamp", Guid.NewGuid().ToString());
                await role.ExecuteNonQueryAsync();
            }
        }

        await using (var user = new NpgsqlCommand(
                         """
                         INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                            email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                            access_failed_count, full_name, status, created_at, updated_at)
                         VALUES (@id, @branch_id, @email, @normalized_email, @user_name, @normalized_user_name,
                                 false, false, false, true, 0, 'G5 User', 'ACTIVE', now(), now())
                         """,
                         connection))
        {
            user.Parameters.AddWithValue("id", userId);
            user.Parameters.AddWithValue("branch_id", (object?)branchId ?? DBNull.Value);
            user.Parameters.AddWithValue("email", $"g5-{unique}@test");
            user.Parameters.AddWithValue("normalized_email", $"G5-{unique}@TEST".ToUpperInvariant());
            user.Parameters.AddWithValue("user_name", $"g5-{unique}");
            user.Parameters.AddWithValue("normalized_user_name", $"G5-{unique}".ToUpperInvariant());
            await user.ExecuteNonQueryAsync();
        }

        if (roleId is not null)
        {
            await using var userRole = new NpgsqlCommand(
                "INSERT INTO user_roles (user_id, role_id) VALUES (@user_id, @role_id)",
                connection);
            userRole.Parameters.AddWithValue("user_id", userId);
            userRole.Parameters.AddWithValue("role_id", roleId.Value);
            await userRole.ExecuteNonQueryAsync();
        }

        if (grantBranchAccess && branchId is not null)
        {
            await using var access = new NpgsqlCommand(
                "INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES (@user_id, @branch_id, NULL, now())",
                connection);
            access.Parameters.AddWithValue("user_id", userId);
            access.Parameters.AddWithValue("branch_id", branchId.Value);
            await access.ExecuteNonQueryAsync();
        }

        if (withMembership && membershipCustomerId is not null)
        {
            await using var membership = new NpgsqlCommand(
                "INSERT INTO customer_user_accounts (customer_id, user_id, contact_id, created_at) VALUES (@customer_id, @user_id, NULL, now())",
                connection);
            membership.Parameters.AddWithValue("customer_id", membershipCustomerId.Value);
            membership.Parameters.AddWithValue("user_id", userId);
            await membership.ExecuteNonQueryAsync();
        }

        return userId;
    }

    private static async Task<int> CountAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }
}
