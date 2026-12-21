using System.Data;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5BranchProtocolTests
{
    [PostgresFact]
    public async Task Concurrent_users_branch_change_in_both_orders_keeps_key_and_command_branch_aligned()
    {
        await using (var harness = await G5Harness.CreateAsync())
        {
            await using (var context = harness.CreateContext())
            {
                await new BranchAccessService(context).ReassignPrimaryBranchAsync(harness.UserId, harness.BranchBId);
            }

            var strategy = new CapturingLockKeyStrategy();
            var request = harness.CreateRequest("g5-branch-change-a-0001");
            var response = await harness.ExecuteAsync(
                request,
                ctx => harness.InsertCustomerAsync(
                    ctx,
                    "Created64a",
                    CancellationToken.None,
                    branchId: strategy.ResolvedBranchId!.Value),
                strategy);

            Assert.False(response.Replayed);
            Assert.Equal(harness.BranchBId, strategy.ResolvedBranchId);

            var record = await ReadRecordAsync(harness.ConnectionString, harness.UserId, "/api/v1/customers");
            Assert.Equal(harness.BranchBId, record.BranchId);
            Assert.Equal(
                harness.BranchBId,
                await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{record.ResourceId}'"));
        }

        await using (var harness = await G5Harness.CreateAsync())
        {
            var pause = new PausingLockKeyStrategy();
            var request = harness.CreateRequest("g5-branch-change-b-0001");
            var g5Task = Task.Run(() => harness.ExecuteAsync(
                request,
                ctx => harness.InsertCustomerAsync(ctx, "Created64b", CancellationToken.None, branchId: harness.BranchId),
                pause));

            await pause.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var reassignTask = Task.Run(async () =>
            {
                await using var context = harness.CreateContext();
                await new BranchAccessService(context).ReassignPrimaryBranchAsync(harness.UserId, harness.BranchBId);
            });

            await WaitForLockWaitAsync(harness.ConnectionString, "%FROM users%FOR UPDATE%");

            pause.Release.TrySetResult();

            var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
            await reassignTask.WaitAsync(TimeSpan.FromSeconds(15));

            Assert.False(response.Replayed);

            var record = await ReadRecordAsync(harness.ConnectionString, harness.UserId, "/api/v1/customers");
            Assert.Equal(harness.BranchId, record.BranchId);
            Assert.Equal(
                harness.BranchId,
                await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{record.ResourceId}'"));

            Assert.Equal(
                harness.BranchBId,
                await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{harness.UserId}'"));
            Assert.Equal(
                1,
                await CountAsync(
                    harness.ConnectionString,
                    $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchBId}' AND access_scope IS NULL"));
            Assert.Equal(
                0,
                await CountAsync(
                    harness.ConnectionString,
                    $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchId}'"));
        }
    }

    [PostgresFact]
    public async Task Primary_branch_reassignment_requires_target_access_and_next_post_customers_uses_new_branch()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = G5HttpRequestValidationTests.NewTag();
        var branchY = await CreateBranchAsync(harness, "Y-" + tag[..8]);
        var userName = "g5-reassign-" + tag;
        var userId = await harness.CreateUserAsync(userName, "Dispatcher", grantBranchAccess: true);

        using var session = await harness.SignInAsync(userName);

        Guid baselineCustomerId;

        using (var created = await session.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(tag),
                   "g5-reassign-baseline-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            baselineCustomerId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(harness.BranchId, document.RootElement.GetProperty("branchId").GetGuid());
        }

        var rejected = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var scope = harness.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<BranchAccessService>();
            await service.ReassignPrimaryBranchAsync(userId, branchY);
        });
        Assert.Contains("user_branch_access", rejected.Message, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(harness.BranchId, await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{userId}'"));
        Assert.Equal(
            1,
            await CountAsync(harness.ConnectionString, $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{userId}'"));
        Assert.Equal(
            1,
            await CountAsync(harness.ConnectionString, $"SELECT count(*)::int FROM customers WHERE id = '{baselineCustomerId}' AND branch_id = '{harness.BranchId}'"));

        using (var scope = harness.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<BranchAccessService>();
            await service.GrantAdditionalBranchAccessAsync(userId, branchY);
            await service.ReassignPrimaryBranchAsync(userId, branchY);
        }

        Assert.Equal(branchY, await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{userId}'"));
        Assert.Equal(
            1,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{userId}' AND branch_id = '{branchY}' AND access_scope IS NULL"));
        Assert.Equal(
            0,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{userId}' AND branch_id = '{harness.BranchId}'"));

        Guid nextCustomerId;

        using (var created = await session.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(tag + "-next"),
                   "g5-reassign-after-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            nextCustomerId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(branchY, document.RootElement.GetProperty("branchId").GetGuid());
        }

        Assert.Equal(
            branchY,
            await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{nextCustomerId}'"));
        Assert.Equal(
            branchY,
            await GuidAsync(
                harness.ConnectionString,
                $"SELECT branch_id FROM client_idempotency_records WHERE user_id = '{userId}' AND endpoint = '/api/v1/customers' AND resource_id = '{nextCustomerId}'"));
    }

    [PostgresFact]
    public async Task Concurrent_primary_branch_reassignment_with_g5_in_both_orders()
    {
        await using (var harness = await G5Harness.CreateAsync())
        {
            var pause = new PausingLockKeyStrategy();
            var request = harness.CreateRequest("g5-reassign-concurrent-a-0001");
            var g5Task = Task.Run(() => harness.ExecuteAsync(
                request,
                ctx => harness.InsertCustomerAsync(ctx, "Reassign82a", CancellationToken.None, branchId: harness.BranchId),
                pause));

            await pause.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var reassignTask = Task.Run(async () =>
            {
                await using var context = harness.CreateContext();
                await new BranchAccessService(context).ReassignPrimaryBranchAsync(harness.UserId, harness.BranchBId);
            });

            await WaitForLockWaitAsync(harness.ConnectionString, "%FROM users%FOR UPDATE%");
            pause.Release.TrySetResult();

            var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
            await reassignTask.WaitAsync(TimeSpan.FromSeconds(15));

            Assert.False(response.Replayed);
            var record = await ReadRecordAsync(harness.ConnectionString, harness.UserId, "/api/v1/customers");
            Assert.Equal(harness.BranchId, record.BranchId);
            Assert.Equal(
                harness.BranchId,
                await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{record.ResourceId}'"));
            Assert.Equal(harness.BranchBId, await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{harness.UserId}'"));
            Assert.Equal(
                1,
                await CountAsync(
                    harness.ConnectionString,
                    $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{harness.UserId}' AND branch_id = '{harness.BranchBId}' AND access_scope IS NULL"));
        }

        await using (var harness = await G5Harness.CreateAsync())
        {
            var user = harness.SecondUserId;

            await using var connection = new NpgsqlConnection(harness.ConnectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await using (var lockUser = new NpgsqlCommand("SELECT id FROM users WHERE id = @user_id FOR UPDATE", connection, transaction))
            {
                lockUser.Parameters.AddWithValue("user_id", user);
                await lockUser.ExecuteScalarAsync();
            }

            await using (var insertAccess = new NpgsqlCommand(
                             "INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES (@user_id, @branch_id, NULL, now())",
                             connection,
                             transaction))
            {
                insertAccess.Parameters.AddWithValue("user_id", user);
                insertAccess.Parameters.AddWithValue("branch_id", harness.BranchBId);
                await insertAccess.ExecuteNonQueryAsync();
            }

            await using (var updateUser = new NpgsqlCommand(
                             "UPDATE users SET branch_id = @branch_id, updated_at = now() WHERE id = @user_id",
                             connection,
                             transaction))
            {
                updateUser.Parameters.AddWithValue("user_id", user);
                updateUser.Parameters.AddWithValue("branch_id", harness.BranchBId);
                await updateUser.ExecuteNonQueryAsync();
            }

            await using (var deleteOld = new NpgsqlCommand(
                             "DELETE FROM user_branch_access WHERE user_id = @user_id AND branch_id = @old_branch_id",
                             connection,
                             transaction))
            {
                deleteOld.Parameters.AddWithValue("user_id", user);
                deleteOld.Parameters.AddWithValue("old_branch_id", harness.BranchId);
                await deleteOld.ExecuteNonQueryAsync();
            }

            var strategy = new CapturingLockKeyStrategy();
            var request = harness.CreateRequest("g5-reassign-concurrent-b-0001", userId: user);
            var g5Task = Task.Run(() => harness.ExecuteAsync(
                request,
                ctx => harness.InsertCustomerAsync(
                    ctx,
                    "Reassign82b",
                    CancellationToken.None,
                    branchId: strategy.ResolvedBranchId ?? harness.BranchId),
                strategy));

            await WaitForLockWaitAsync(harness.ConnectionString, "%FROM users%FOR SHARE%");
            await transaction.CommitAsync();

            var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(response.Replayed);
            Assert.Equal(harness.BranchBId, strategy.ResolvedBranchId);

            var record = await ReadRecordAsync(harness.ConnectionString, user, "/api/v1/customers");
            Assert.Equal(harness.BranchBId, record.BranchId);
            Assert.Equal(
                harness.BranchBId,
                await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{record.ResourceId}'"));
            Assert.Equal(harness.BranchBId, await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{user}'"));
            Assert.Equal(
                1,
                await CountAsync(
                    harness.ConnectionString,
                    $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND branch_id = '{harness.BranchBId}' AND access_scope IS NULL"));
            Assert.Equal(
                0,
                await CountAsync(
                    harness.ConnectionString,
                    $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND branch_id = '{harness.BranchId}'"));
        }
    }

    [PostgresFact]
    public async Task Sequential_primary_access_protection_and_atomic_reassignment()
    {
        await using var harness = await G5Harness.CreateAsync();
        var user = harness.SecondUserId;
        var branchZ = await InsertBranchAsync(harness.ConnectionString, "G5-Z");

        await using (var context = harness.CreateContext())
        {
            var service = new BranchAccessService(context);

            var revoke = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.RevokeAdditionalBranchAccessAsync(user, harness.BranchId));
            Assert.Contains("primary", revoke.Message, StringComparison.OrdinalIgnoreCase);

            var scope = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.SetAccessScopeAsync(user, harness.BranchId, "branch-admin"));
            Assert.Contains("access_scope", scope.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(
            1,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND branch_id = '{harness.BranchId}' AND access_scope IS NULL"));
        Assert.Equal(
            0,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND access_scope IS NOT NULL"));

        await using (var context = harness.CreateContext())
        {
            await new BranchAccessService(context).ReassignPrimaryBranchAsync(user, branchZ, createTargetAccess: true);
        }

        Assert.Equal(branchZ, await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM users WHERE id = '{user}'"));
        Assert.Equal(
            1,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND branch_id = '{branchZ}' AND access_scope IS NULL"));
        Assert.Equal(
            0,
            await CountAsync(
                harness.ConnectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{user}' AND branch_id = '{harness.BranchId}'"));

        await using (var context = harness.CreateContext())
        {
            await new BranchAccessService(context).GrantAdditionalBranchAccessAsync(user, harness.BranchBId);
        }

        var pause = new PausingLockKeyStrategy();
        var request = harness.CreateRequest("g5-protection-83-0001", userId: user, branchId: harness.BranchBId);
        var g5Task = Task.Run(() => harness.ExecuteAsync(
            request,
            ctx => harness.InsertCustomerAsync(ctx, "Protected83", CancellationToken.None, branchId: harness.BranchBId),
            pause));

        await pause.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await Task.Run(async () =>
        {
            await using var context = harness.CreateContext();
            await new BranchAccessService(context).RevokeAdditionalBranchAccessAsync(user, harness.BranchBId);
        }).WaitAsync(TimeSpan.FromSeconds(10));

        pause.Release.TrySetResult();
        var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(response.Replayed);

        var record = await ReadRecordAsync(harness.ConnectionString, user, "/api/v1/customers");
        Assert.Equal(harness.BranchBId, record.BranchId);

        var denied = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(
            harness.CreateRequest("g5-protection-83-0002", userId: user, branchId: harness.BranchBId)));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("branch_access_denied", denied.Code);
    }

    [PostgresFact]
    public async Task Concurrent_additional_access_revoke_after_g5_authorization_does_not_cancel_current_command()
    {
        await using var harness = await G5Harness.CreateAsync();
        var user = harness.SecondUserId;

        await using (var context = harness.CreateContext())
        {
            await new BranchAccessService(context).GrantAdditionalBranchAccessAsync(user, harness.BranchBId);
        }

        var pause = new PausingLockKeyStrategy();
        var request = harness.CreateRequest("g5-revoke-84-0001", userId: user, branchId: harness.BranchBId);
        var g5Task = Task.Run(() => harness.ExecuteAsync(
            request,
            ctx => harness.InsertCustomerAsync(ctx, "Revoked84", CancellationToken.None, branchId: harness.BranchBId),
            pause));

        await pause.Paused.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var stopwatch = Stopwatch.StartNew();

        await using (var connection = new NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await using (var shareUser = new NpgsqlCommand("SELECT id FROM users WHERE id = @user_id FOR SHARE", connection, transaction))
            {
                shareUser.Parameters.AddWithValue("user_id", user);
                await shareUser.ExecuteScalarAsync();
            }

            await using (var deleteAccess = new NpgsqlCommand(
                             "DELETE FROM user_branch_access WHERE user_id = @user_id AND branch_id = @branch_id",
                             connection,
                             transaction))
            {
                deleteAccess.Parameters.AddWithValue("user_id", user);
                deleteAccess.Parameters.AddWithValue("branch_id", harness.BranchBId);
                Assert.Equal(1, await deleteAccess.ExecuteNonQueryAsync());
            }

            await transaction.CommitAsync();
        }

        stopwatch.Stop();
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"Revocation waited {stopwatch.Elapsed}");

        pause.Release.TrySetResult();
        var response = await g5Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.False(response.Replayed);

        var record = await ReadRecordAsync(harness.ConnectionString, user, "/api/v1/customers");
        Assert.Equal(harness.BranchBId, record.BranchId);
        Assert.Equal(
            harness.BranchBId,
            await GuidAsync(harness.ConnectionString, $"SELECT branch_id FROM customers WHERE id = '{record.ResourceId}'"));

        var denied = await Assert.ThrowsAsync<G5Exception>(() => harness.ExecuteAsync(
            harness.CreateRequest("g5-revoke-84-0002", userId: user, branchId: harness.BranchBId)));
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("branch_access_denied", denied.Code);
        Assert.Equal(1, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Initial_primary_branch_assignment_is_atomic_and_guarded()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var connectionString = harness.ConnectionString;
        var branchY = await CreateBranchAsync(harness, "Y-" + G5HttpRequestValidationTests.NewTag()[..8]);

        Assert.Equal(harness.BranchId, await GuidAsync(connectionString, $"SELECT branch_id FROM users WHERE id = '{harness.AdminUserId}'"));
        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{harness.AdminUserId}' AND branch_id = '{harness.BranchId}' AND access_scope IS NULL"));

        var firstUserId = await InsertUserAsync(harness, null);

        await using (var locker = new NpgsqlConnection(connectionString))
        {
            await locker.OpenAsync();
            await using var lockerTransaction = await locker.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await using (var lockUser = new NpgsqlCommand("SELECT id FROM users WHERE id = @user_id FOR UPDATE", locker, lockerTransaction))
            {
                lockUser.Parameters.AddWithValue("user_id", firstUserId);
                await lockUser.ExecuteScalarAsync();
            }

            var assignTask = Task.Run(async () =>
            {
                using var scope = harness.Services.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<BranchAccessService>();
                await service.AssignFirstPrimaryBranchAsync(firstUserId, branchY);
            });

            await WaitForLockWaitAsync(connectionString, "%FROM users%FOR UPDATE%");
            await lockerTransaction.RollbackAsync();
            await assignTask.WaitAsync(TimeSpan.FromSeconds(15));
        }

        Assert.Equal(branchY, await GuidAsync(connectionString, $"SELECT branch_id FROM users WHERE id = '{firstUserId}'"));
        Assert.Equal(
            1,
            await CountAsync(
                connectionString,
                $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{firstUserId}' AND branch_id = '{branchY}' AND access_scope IS NULL"));

        var scopedUserId = await InsertUserAsync(harness, null);
        await harness.ExecuteSqlAsync(
            $"INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES ('{scopedUserId}', '{branchY}', 'elevated', now())");

        var assignRejected = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var scope = harness.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<BranchAccessService>().AssignFirstPrimaryBranchAsync(scopedUserId, branchY);
        });
        Assert.Contains("access_scope", assignRejected.Message, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(1, await CountAsync(connectionString, $"SELECT count(*)::int FROM users WHERE id = '{scopedUserId}' AND branch_id IS NULL"));

        var noPrimaryUserId = await InsertUserAsync(harness, null);
        var reassignRejected = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var scope = harness.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<BranchAccessService>()
                .ReassignPrimaryBranchAsync(noPrimaryUserId, branchY, createTargetAccess: true);
        });
        Assert.Contains("no primary branch", reassignRejected.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await CountAsync(connectionString, $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{noPrimaryUserId}'"));

        var failedAccessUserId = Guid.NewGuid();
        var missingBranch = Guid.NewGuid();

        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await InsertUserRowAsync(connection, transaction, failedAccessUserId, branchY);

            var insertAccess = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand(
                    "INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES (@user_id, @branch_id, NULL, now())",
                    connection,
                    transaction);
                command.Parameters.AddWithValue("user_id", failedAccessUserId);
                command.Parameters.AddWithValue("branch_id", missingBranch);
                await command.ExecuteNonQueryAsync();
            });
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, insertAccess.SqlState);
            await transaction.RollbackAsync();
        }

        Assert.Equal(0, await CountAsync(connectionString, $"SELECT count(*)::int FROM users WHERE id = '{failedAccessUserId}'"));

        var failedUpdateUserId = Guid.NewGuid();

        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await InsertUserRowAsync(connection, transaction, failedUpdateUserId, null);

            await using (var insertAccess = new NpgsqlCommand(
                             "INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES (@user_id, @branch_id, NULL, now())",
                             connection,
                             transaction))
            {
                insertAccess.Parameters.AddWithValue("user_id", failedUpdateUserId);
                insertAccess.Parameters.AddWithValue("branch_id", branchY);
                await insertAccess.ExecuteNonQueryAsync();
            }

            var updateUser = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var command = new NpgsqlCommand(
                    "UPDATE users SET branch_id = @branch_id WHERE id = @user_id",
                    connection,
                    transaction);
                command.Parameters.AddWithValue("user_id", failedUpdateUserId);
                command.Parameters.AddWithValue("branch_id", missingBranch);
                await command.ExecuteNonQueryAsync();
            });
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, updateUser.SqlState);
            await transaction.RollbackAsync();
        }

        Assert.Equal(0, await CountAsync(connectionString, $"SELECT count(*)::int FROM users WHERE id = '{failedUpdateUserId}'"));
        Assert.Equal(0, await CountAsync(connectionString, $"SELECT count(*)::int FROM user_branch_access WHERE user_id = '{failedUpdateUserId}'"));
    }

    private static async Task InsertUserRowAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid userId,
        Guid? branchId)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                               email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                               access_failed_count, full_name, status, created_at, updated_at)
            VALUES (@id, @branch_id, @email, @normalized_email, @user_name, @normalized_user_name,
                    false, false, false, true, 0, 'G5 Protocol User', 'ACTIVE', now(), now())
            """,
            connection,
            transaction);
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("branch_id", (object?)branchId ?? DBNull.Value);
        command.Parameters.AddWithValue("email", $"proto-{userId:N}@test");
        command.Parameters.AddWithValue("normalized_email", $"PROTO-{userId:N}@TEST".ToUpperInvariant());
        command.Parameters.AddWithValue("user_name", $"proto-{userId:N}");
        command.Parameters.AddWithValue("normalized_user_name", $"PROTO-{userId:N}".ToUpperInvariant());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> InsertUserAsync(G5HttpHarness harness, Guid? branchId)
    {
        var userId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                access_failed_count, full_name, status, created_at, updated_at)
             VALUES ('{userId}', {(branchId is null ? "NULL" : $"'{branchId}'")}, 'proto-{userId:N}@test', 'PROTO-{userId:N}@TEST', 'proto-{userId:N}', 'PROTO-{userId:N}', false, false, false, true, 0, 'G5 Protocol User', 'ACTIVE', now(), now());
             """);
        return userId;
    }

    private static async Task<Guid> InsertBranchAsync(string connectionString, string code)
    {
        var branchId = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO branches (id, code, name, display_timezone, is_active, created_at) VALUES (@id, @code, @name, 'UTC', true, now())",
            connection);
        command.Parameters.AddWithValue("id", branchId);
        command.Parameters.AddWithValue("code", code);
        command.Parameters.AddWithValue("name", "Branch " + code);
        await command.ExecuteNonQueryAsync();
        return branchId;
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

    private static async Task WaitForLockWaitAsync(
        string connectionString,
        string queryPattern,
        int timeoutMilliseconds = 8000)
    {
        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*)::int
                FROM pg_stat_activity
                WHERE datname = current_database()
                  AND state = 'active'
                  AND wait_event_type = 'Lock'
                  AND query ILIKE @pattern
                """,
                connection);
            command.Parameters.AddWithValue("pattern", queryPattern);
            var waiting = (int)(await command.ExecuteScalarAsync() ?? 0);

            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(40);
        }

        throw new TimeoutException($"No backend is waiting on a lock matching '{queryPattern}'.");
    }

    private static async Task<(Guid BranchId, Guid ResourceId)> ReadRecordAsync(
        string connectionString,
        Guid userId,
        string endpoint)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT branch_id, resource_id FROM client_idempotency_records WHERE user_id = @user_id AND endpoint = @endpoint ORDER BY created_at DESC LIMIT 1",
            connection);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("endpoint", endpoint);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetGuid(0), reader.GetGuid(1));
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

    private sealed class CapturingLockKeyStrategy : IG5LockKeyStrategy
    {
        public Guid? ResolvedBranchId { get; private set; }

        public long Compute(G5CommandRequest request)
        {
            ResolvedBranchId = request.BranchId;
            return DefaultG5LockKeyStrategy.Instance.Compute(request);
        }
    }

    private sealed class PausingLockKeyStrategy : IG5LockKeyStrategy
    {
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public long Compute(G5CommandRequest request)
        {
            Paused.TrySetResult();
            Release.Task.GetAwaiter().GetResult();
            return DefaultG5LockKeyStrategy.Instance.Compute(request);
        }
    }
}
