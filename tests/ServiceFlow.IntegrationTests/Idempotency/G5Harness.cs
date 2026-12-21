using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Idempotency;

internal sealed class G5Harness : IAsyncDisposable
{
    private readonly DisposablePostgresDatabase _database;

    private G5Harness(
        DisposablePostgresDatabase database,
        Guid branchId,
        Guid branchBId,
        Guid userId,
        Guid secondUserId,
        Guid customerId,
        Guid customerBId)
    {
        _database = database;
        BranchId = branchId;
        BranchBId = branchBId;
        UserId = userId;
        SecondUserId = secondUserId;
        CustomerId = customerId;
        CustomerBId = customerBId;
    }

    public string ConnectionString => _database.ConnectionString;

    public Guid BranchId { get; }

    public Guid BranchBId { get; }

    public Guid UserId { get; }

    public Guid SecondUserId { get; }

    public Guid CustomerId { get; }

    public Guid CustomerBId { get; }

    public static async Task<G5Harness> CreateAsync()
    {
        var database = await DisposablePostgresDatabase.CreateAsync();

        try
        {
            await using var context = database.CreateContext();
            await context.Database.MigrateAsync();

            var branchId = Guid.NewGuid();
            var branchBId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var secondUserId = Guid.NewGuid();
            var customerId = Guid.NewGuid();
            var customerBId = Guid.NewGuid();
            var roleId = Guid.NewGuid();

            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
                VALUES ({branchId}, 'G5-HQ', 'G5 HQ', 'UTC', true, now()),
                       ({branchBId}, 'G5-B', 'G5 Branch B', 'UTC', true, now());

                INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp)
                VALUES ({roleId}, 'ADMINISTRATOR', 'Administrator', 'ADMINISTRATOR', {Guid.NewGuid().ToString()});

                INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                   email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                   access_failed_count, full_name, status, created_at, updated_at)
                VALUES ({userId}, {branchId}, 'g5-admin@test', 'G5-ADMIN@TEST', 'g5-admin', 'G5-ADMIN',
                        false, false, false, true, 0, 'G5 Admin', 'ACTIVE', now(), now()),
                       ({secondUserId}, {branchId}, 'g5-admin2@test', 'G5-ADMIN2@TEST', 'g5-admin2', 'G5-ADMIN2',
                        false, false, false, true, 0, 'G5 Admin 2', 'ACTIVE', now(), now());

                INSERT INTO user_roles (user_id, role_id) VALUES ({userId}, {roleId}), ({secondUserId}, {roleId});
                INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
                VALUES ({userId}, {branchId}, NULL, now()),
                       ({userId}, {branchBId}, NULL, now()),
                       ({secondUserId}, {branchId}, NULL, now());

                INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
                VALUES ({customerId}, {branchId}, 'G5 Customer', 'Owner', '+1', 'g5-customer@test', 'Test', 'ACTIVE', now(), now()),
                       ({customerBId}, {branchBId}, 'G5 Customer B', 'Owner', '+2', 'g5-customer-b@test', 'Test', 'ACTIVE', now(), now());
                """);

            return new G5Harness(
                database,
                branchId,
                branchBId,
                userId,
                secondUserId,
                customerId,
                customerBId);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    public G5CommandRequest CreateRequest(
        string key,
        string body = "{\"name\":\"New\"}",
        G5Scope scope = G5Scope.Branch,
        Guid? userId = null,
        Guid? customerId = null,
        Guid? branchId = null,
        string endpoint = "/api/v1/customers",
        string routeTemplate = "/api/v1/customers",
        bool allowCustomerMembership = false)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var canonicalBody = CanonicalJson.Canonicalize(bodyBytes);

        return new G5CommandRequest(
            userId ?? UserId,
            scope,
            branchId,
            endpoint,
            routeTemplate,
            IdempotencyKey.ComputeHash(key),
            RequestFingerprint.Compute(
                "POST",
                routeTemplate,
                endpoint,
                null,
                Array.Empty<KeyValuePair<string, string>>(),
                canonicalBody),
            CustomerId: customerId,
            AllowCustomerMembership: allowCustomerMembership);
    }

    public async Task<G5Response> ExecuteAsync(
        G5CommandRequest request,
        Func<ServiceFlowDbContext, Task<G5CommandOutcome>>? command = null,
        IG5LockKeyStrategy? lockKeyStrategy = null)
    {
        await using var context = _database.CreateContext();
        var service = new G5IdempotencyService(
            context,
            NullLogger<G5IdempotencyService>.Instance,
            lockKeyStrategy);

        return await service.ExecuteAsync(
            request,
            async cancellationToken =>
            {
                if (command is not null)
                {
                    return await command(context);
                }

                return await InsertCustomerAsync(context, "Created", cancellationToken);
            },
            CancellationToken.None);
    }

    public async Task<G5CommandOutcome> InsertCustomerAsync(
        ServiceFlowDbContext context,
        string label,
        CancellationToken cancellationToken = default,
        Guid? branchId = null)
    {
        var newCustomerId = Guid.NewGuid();
        var targetBranchId = branchId ?? BranchId;
        var customerName = label + " " + newCustomerId;
        var customerEmail = newCustomerId + "@test";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, status, created_at, updated_at)
            VALUES ({newCustomerId}, {targetBranchId}, {customerName}, 'Owner', '+1', {customerEmail}, 'Test', 'ACTIVE', now(), now())
            """,
            cancellationToken);
        return G5CommandOutcome.Created(
            Encoding.UTF8.GetBytes("{\"created\":true}"),
            newCustomerId,
            "customer",
            $"/api/v1/customers/{newCustomerId}");
    }

    public async Task ExpireRecordsAsync()
    {
        var created = DateTimeOffset.UtcNow.AddHours(-169);
        var expires = created.AddHours(168);
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "UPDATE client_idempotency_records SET created_at = @created, expires_at = @expires",
            connection);
        command.Parameters.AddWithValue("created", created);
        command.Parameters.AddWithValue("expires", expires);
        await command.ExecuteNonQueryAsync();
    }

    public ServiceFlowDbContext CreateContext() => _database.CreateContext();

    public async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<int> CountAsync(string table)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT count(*)::int FROM {table}", connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }

    public async Task InsertCompetingRecordAsync(
        G5CommandRequest request,
        byte[]? fingerprint = null,
        int responseStatus = 201,
        byte[]? responseBody = null,
        bool expired = false,
        string? location = null)
    {
        var body = responseBody ?? Encoding.UTF8.GetBytes("{\"stored\":true}");
        var headersJson = location is null
            ? "[]"
            : System.Text.Json.JsonSerializer.Serialize(new[] { new { name = "Location", value = location } });

        var now = DateTimeOffset.UtcNow;
        now = now.AddTicks(-(now.Ticks % 10));
        var createdAt = expired ? now.AddHours(-169) : now;
        var expiresAt = createdAt.AddHours(168);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO client_idempotency_records
                (id, user_id, scope_kind, branch_id, method, endpoint, key_hash, fingerprint,
                 response_status, response_body, response_headers, resource_type, resource_id,
                 created_at, expires_at)
            VALUES
                (@id, @user_id, @scope_kind, @branch_id, 'POST', @endpoint, @key_hash, @fingerprint,
                 @response_status, @response_body, CAST(@response_headers AS jsonb), NULL, NULL,
                 @created_at, @expires_at)
            """,
            connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("user_id", request.UserId);
        command.Parameters.AddWithValue("scope_kind", request.Scope == G5Scope.Branch ? "BRANCH" : "GLOBAL");
        command.Parameters.AddWithValue(
            "branch_id",
            (object?)(request.Scope == G5Scope.Branch ? request.BranchId ?? BranchId : null) ?? DBNull.Value);
        command.Parameters.AddWithValue("endpoint", request.Endpoint);
        command.Parameters.AddWithValue("key_hash", request.KeyHash);
        command.Parameters.AddWithValue("fingerprint", fingerprint ?? request.Fingerprint);
        command.Parameters.AddWithValue("response_status", responseStatus);
        command.Parameters.AddWithValue("response_body", body);
        command.Parameters.AddWithValue("response_headers", headersJson);
        command.Parameters.AddWithValue("created_at", createdAt);
        command.Parameters.AddWithValue("expires_at", expiresAt);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<bool> TryAdvisoryLockFromSeparateConnectionAsync(long lockKey)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT pg_try_advisory_xact_lock(@lock_key)",
            connection,
            transaction);
        command.Parameters.AddWithValue("lock_key", lockKey);
        var acquired = (bool)(await command.ExecuteScalarAsync() ?? false);
        await transaction.RollbackAsync();
        return acquired;
    }

    public async Task<int> CountCustomersAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*)::int FROM customers", connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }

    public async Task<int> CountRecordsAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*)::int FROM client_idempotency_records", connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }

    public long ComputeLockKey(G5CommandRequest request) =>
        IdempotencyLockKey.Compute(
            request.Scope,
            request.UserId,
            request.Scope == G5Scope.Branch ? request.BranchId ?? BranchId : null,
            "POST",
            request.Endpoint,
            request.KeyHash);

    public async ValueTask DisposeAsync()
    {
        await _database.DisposeAsync();
    }
}
