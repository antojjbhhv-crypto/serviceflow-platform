using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5IdentityTests
{
    [PostgresFact]
    public async Task Role_code_and_name_are_separate_persisted_fields_with_unique_normalized_name_concurrency_stamp_and_claims_from_user_roles()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var roleId = Guid.NewGuid();

        using (var scope = harness.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ServiceFlowRole>>();
            var role = new ServiceFlowRole { Id = roleId, Code = "G5ROLE", Name = "G5 Role" };
            var createResult = await roleManager.CreateAsync(role);
            Assert.True(createResult.Succeeded);
        }

        string originalStamp;
        string renamedStamp;

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();

            await using (var select = new NpgsqlCommand(
                             "SELECT code, name, normalized_name, concurrency_stamp FROM roles WHERE id = @id",
                             connection))
            {
                select.Parameters.AddWithValue("id", roleId);
                await using var reader = await select.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("G5ROLE", reader.GetString(0));
                Assert.Equal("G5 Role", reader.GetString(1));
                Assert.Equal("G5 ROLE", reader.GetString(2));
                originalStamp = reader.GetString(3);
            }

            using (var scope = harness.Services.CreateScope())
            {
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ServiceFlowRole>>();
                var loaded = await roleManager.FindByIdAsync(roleId.ToString());
                Assert.NotNull(loaded);
                loaded!.Name = "G5 Role Renamed";
                var updateResult = await roleManager.UpdateAsync(loaded);
                Assert.True(updateResult.Succeeded);
            }

            await using (var select = new NpgsqlCommand(
                             "SELECT code, name, normalized_name, concurrency_stamp FROM roles WHERE id = @id",
                             connection))
            {
                select.Parameters.AddWithValue("id", roleId);
                await using var reader = await select.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("G5ROLE", reader.GetString(0));
                Assert.Equal("G5 Role Renamed", reader.GetString(1));
                Assert.Equal("G5 ROLE RENAMED", reader.GetString(2));
                renamedStamp = reader.GetString(3);
            }

            Assert.NotEqual(originalStamp, renamedStamp);

            await using (var duplicate = new NpgsqlCommand(
                             """
                             INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp)
                             VALUES (gen_random_uuid(), 'G5ROLE2', 'g5 role renamed', 'G5 ROLE RENAMED', @stamp)
                             """,
                             connection))
            {
                duplicate.Parameters.AddWithValue("stamp", Guid.NewGuid().ToString());
                var exception = await Assert.ThrowsAsync<PostgresException>(() => duplicate.ExecuteNonQueryAsync());
                Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
                Assert.Equal("ux_roles_normalized_name", exception.ConstraintName);
            }
        }

        await using (var staleContext = new ServiceFlowDbContext(CreateOptions(harness.ConnectionString)))
        {
            var staleRole = await staleContext.Roles.SingleAsync(role => role.Id == roleId);

            using (var scope = harness.Services.CreateScope())
            {
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ServiceFlowRole>>();
                var loaded = await roleManager.FindByIdAsync(roleId.ToString());
                loaded!.Name = "G5 Role Second";
                Assert.True((await roleManager.UpdateAsync(loaded)).Succeeded);
            }

            staleRole.Name = "G5 Role Stale";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
        }

        var userId = await harness.CreateUserAsync("g5-role-claims-user", "Manager");

        using (var session = await harness.SignInAsync("g5-role-claims-user"))
        {
            using var me = await session.GetAsync("/api/v1/auth/me");
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            Assert.Contains("Manager", await ReadRolesAsync(me));
        }

        await harness.ExecuteSqlAsync($"DELETE FROM user_roles WHERE user_id = '{userId}'");

        using (var session = await harness.SignInAsync("g5-role-claims-user"))
        {
            using var me = await session.GetAsync("/api/v1/auth/me");
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            Assert.DoesNotContain("Manager", await ReadRolesAsync(me));
        }
    }

    [PostgresFact]
    public async Task User_concurrency_stamp_is_a_concurrency_token_and_security_stamp_is_a_separate_field()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var userId = await harness.CreateUserAsync("g5-concurrency-user", "Dispatcher");

        string concurrencyStamp;
        string securityStamp;

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var select = new NpgsqlCommand(
                "SELECT concurrency_stamp, security_stamp FROM users WHERE id = @id",
                connection);
            select.Parameters.AddWithValue("id", userId);
            await using var reader = await select.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            concurrencyStamp = reader.GetString(0);
            securityStamp = reader.GetString(1);
        }

        Assert.False(string.IsNullOrWhiteSpace(concurrencyStamp));
        Assert.False(string.IsNullOrWhiteSpace(securityStamp));
        Assert.NotEqual(concurrencyStamp, securityStamp);

        using (var scope = harness.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            Assert.True((await userManager.UpdateSecurityStampAsync(user!)).Succeeded);
        }

        string rotatedConcurrencyStamp;
        string rotatedSecurityStamp;

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var select = new NpgsqlCommand(
                "SELECT concurrency_stamp, security_stamp FROM users WHERE id = @id",
                connection);
            select.Parameters.AddWithValue("id", userId);
            await using var reader = await select.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            rotatedConcurrencyStamp = reader.GetString(0);
            rotatedSecurityStamp = reader.GetString(1);
        }

        Assert.NotEqual(securityStamp, rotatedSecurityStamp);
        Assert.NotEqual(rotatedConcurrencyStamp, rotatedSecurityStamp);
        Assert.NotEqual(concurrencyStamp, rotatedConcurrencyStamp);

        await using (var staleContext = new ServiceFlowDbContext(CreateOptions(harness.ConnectionString)))
        {
            var staleUser = await staleContext.Users.SingleAsync(user => user.Id == userId);

            using (var scope = harness.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                user!.DisplayName = "G5 Concurrency Renamed";
                Assert.True((await userManager.UpdateAsync(user)).Succeeded);
            }

            staleUser.DisplayName = "G5 Stale Save";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());
        }
    }

    [PostgresFact]
    public async Task Login_requires_active_status_and_does_not_disclose_status()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var userId = await harness.CreateUserAsync("g5-login-user", "Dispatcher");

        var active = await harness.ProbeLoginAsync("g5-login-user", G5HttpHarness.AdminPassword);
        Assert.Equal(200, active.LoginStatus);
        Assert.Equal(200, active.MeStatus);

        var wrongPassword = await harness.ProbeLoginAsync("g5-login-user", "WrongPassword!2026");
        Assert.Equal(401, wrongPassword.LoginStatus);
        Assert.Equal(401, wrongPassword.MeStatus);

        await harness.ExecuteSqlAsync($"UPDATE users SET status = 'INACTIVE' WHERE id = '{userId}'");

        var inactive = await harness.ProbeLoginAsync("g5-login-user", G5HttpHarness.AdminPassword);
        Assert.Equal(401, inactive.LoginStatus);
        Assert.Equal(401, inactive.MeStatus);
        Assert.Equal(ErrorSignature(wrongPassword.LoginBody), ErrorSignature(inactive.LoginBody));

        await harness.ExecuteSqlAsync($"UPDATE users SET status = 'SUSPENDED' WHERE id = '{userId}'");

        var suspended = await harness.ProbeLoginAsync("g5-login-user", G5HttpHarness.AdminPassword);
        Assert.Equal(401, suspended.LoginStatus);
        Assert.Equal(401, suspended.MeStatus);
        Assert.Equal(ErrorSignature(wrongPassword.LoginBody), ErrorSignature(suspended.LoginBody));

        await harness.ExecuteSqlAsync($"UPDATE users SET status = 'ACTIVE' WHERE id = '{userId}'");

        var reactivated = await harness.ProbeLoginAsync("g5-login-user", G5HttpHarness.AdminPassword);
        Assert.Equal(200, reactivated.LoginStatus);
        Assert.Equal(200, reactivated.MeStatus);
    }

    [PostgresFact]
    public async Task Issued_cookie_with_inactive_status_cannot_execute_or_replay_g5_command()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var userId = await harness.CreateUserAsync("g5-cookie-user", "Dispatcher");
        using var session = await harness.SignInAsync("g5-cookie-user");

        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string replayKey = "g5-cookie-replay-0001";
        byte[] storedBody;

        using (var created = await session.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, replayKey)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            storedBody = await created.Content.ReadAsByteArrayAsync();
        }

        var customersAfterCreate = await harness.CountAsync("customers");
        var recordsAfterCreate = await harness.CountAsync("client_idempotency_records");

        await harness.ExecuteSqlAsync($"UPDATE users SET status = 'INACTIVE' WHERE id = '{userId}'");

        using (var replay = await session.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, replayKey)))
        {
            Assert.True(replay.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
            Assert.Equal("unauthorized", await G5HttpRequestValidationTests.ReadErrorCodeAsync(replay));
            Assert.Null(replay.Headers.Location);
            Assert.NotEqual(storedBody, await replay.Content.ReadAsByteArrayAsync());
        }

        using (var fresh = await session.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag()),
                   "g5-cookie-new-000001")))
        {
            Assert.True(fresh.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
            Assert.Equal("unauthorized", await G5HttpRequestValidationTests.ReadErrorCodeAsync(fresh));
        }

        Assert.Equal(customersAfterCreate, await harness.CountAsync("customers"));
        Assert.Equal(recordsAfterCreate, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Concurrent_user_deactivation_waits_for_g5_for_share_and_next_command_is_rejected()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-deactivate-user-1");
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Before deactivation").ConfigureAwait(false);
        }));

        Task<int>? deactivateTask = null;
        NpgsqlConnection? connection = null;
        NpgsqlCommand? update = null;

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            update = new NpgsqlCommand(
                "UPDATE users SET status = 'INACTIVE' WHERE id = @user_id",
                connection);
            update.Parameters.AddWithValue("user_id", harness.UserId);
            deactivateTask = update.ExecuteNonQueryAsync();

            await WaitForLockWaiterAsync(harness.ConnectionString, TimeSpan.FromSeconds(5));
            Assert.False(deactivateTask.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        try
        {
            var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(completed.Replayed);
            Assert.Equal(1, await deactivateTask!.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            if (update is not null)
            {
                await update.DisposeAsync();
            }

            if (connection is not null)
            {
                await connection.DisposeAsync();
            }
        }

        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        var rejected = await Assert.ThrowsAsync<G5Exception>(
            () => harness.ExecuteAsync(harness.CreateRequest("g5-deactivate-user-2")));
        Assert.Equal(401, rejected.StatusCode);
        Assert.Equal("unauthorized", rejected.Code);
        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Identity_field_updates_wait_for_g5_and_apply_after_commit_without_deadlock()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();
        var request = harness.CreateRequest("g5-identity-fields-1");
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var g5Task = Task.Run(() => harness.ExecuteAsync(request, async context =>
        {
            acquired.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return await harness.InsertCustomerAsync(context, "Identity fields").ConfigureAwait(false);
        }));

        Task<int>? identityUpdateTask = null;
        NpgsqlConnection? connection = null;
        NpgsqlCommand? update = null;

        try
        {
            await acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

            connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            update = new NpgsqlCommand(
                """
                UPDATE users
                SET access_failed_count = access_failed_count + 1,
                    lockout_end_utc = clock_timestamp() + interval '5 minutes',
                    security_stamp = 'rotated-' || gen_random_uuid()::text
                WHERE id = @user_id
                """,
                connection);
            update.Parameters.AddWithValue("user_id", harness.UserId);
            identityUpdateTask = update.ExecuteNonQueryAsync();

            await WaitForLockWaiterAsync(harness.ConnectionString, TimeSpan.FromSeconds(5));
            Assert.False(identityUpdateTask.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        try
        {
            var completed = await g5Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(completed.Replayed);
            Assert.Equal(1, await identityUpdateTask!.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            if (update is not null)
            {
                await update.DisposeAsync();
            }

            if (connection is not null)
            {
                await connection.DisposeAsync();
            }
        }

        Assert.Equal(before + 1, await harness.CountCustomersAsync());
        Assert.Equal(1, await harness.CountRecordsAsync());

        await using (var verifyConnection = new NpgsqlConnection(harness.ConnectionString))
        {
            await verifyConnection.OpenAsync();
            await using var select = new NpgsqlCommand(
                "SELECT access_failed_count, lockout_end_utc, security_stamp FROM users WHERE id = @user_id",
                verifyConnection);
            select.Parameters.AddWithValue("user_id", harness.UserId);
            await using var reader = await select.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.IsDBNull(1));
            Assert.StartsWith("rotated-", reader.GetString(2));
        }
    }

    private static DbContextOptions<ServiceFlowDbContext> CreateOptions(string connectionString) =>
        new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

    private static async Task<List<string?>> ReadRolesAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement
            .GetProperty("roles")
            .EnumerateArray()
            .Select(item => item.GetString())
            .ToList();
    }

    private static (string? Code, string? Message) ErrorSignature(string body)
    {
        using var document = JsonDocument.Parse(body);
        var error = document.RootElement.GetProperty("error");
        return (error.GetProperty("code").GetString(), error.GetProperty("message").GetString());
    }

    internal static async Task WaitForLockWaiterAsync(string connectionString, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*)::int
                FROM pg_stat_activity
                WHERE datname = current_database()
                  AND pid <> pg_backend_pid()
                  AND wait_event_type = 'Lock'
                """,
                connection);

            var waiting = (int)(await command.ExecuteScalarAsync().ConfigureAwait(false) ?? 0);
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        throw new TimeoutException("No session started waiting on a lock.");
    }
}
