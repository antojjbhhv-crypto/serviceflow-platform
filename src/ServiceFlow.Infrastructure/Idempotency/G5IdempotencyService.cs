using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ServiceFlow.Application.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Infrastructure.Idempotency;

public sealed class G5IdempotencyService
{
    private const int MaximumResponseBodyBytes = 65_536;

    private static readonly HashSet<string> AllowedResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Location",
        "Content-Type",
        "ETag"
    };

    private static readonly HashSet<string> G5UniqueIndexes = new(StringComparer.Ordinal)
    {
        "ux_client_idempotency_records_branch",
        "ux_client_idempotency_records_global"
    };

    private readonly ServiceFlowDbContext _dbContext;
    private readonly ILogger<G5IdempotencyService> _logger;
    private readonly IG5LockKeyStrategy _lockKeyStrategy;

    public G5IdempotencyService(
        ServiceFlowDbContext dbContext,
        ILogger<G5IdempotencyService> logger,
        IG5LockKeyStrategy? lockKeyStrategy = null)
    {
        _dbContext = dbContext;
        _logger = logger;
        _lockKeyStrategy = lockKeyStrategy ?? DefaultG5LockKeyStrategy.Instance;
    }

    public async Task<G5Response> ExecuteAsync(
        G5CommandRequest request,
        Func<CancellationToken, Task<G5CommandOutcome>> command,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var effectiveRequest = request;
        var connection = _dbContext.Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        await _dbContext.Database.UseTransactionAsync(transaction, cancellationToken);

        var preAdvisoryPhase = true;

        try
        {
            await ExecuteAsync(connection, transaction, "SET LOCAL lock_timeout = '2s'", cancellationToken);

            var user = await ReadUserForShareAsync(
                connection,
                transaction,
                request.UserId,
                cancellationToken);

            if (user is null || !string.Equals(user.Status, "ACTIVE", StringComparison.Ordinal))
            {
                throw G5Exception.Unauthorized();
            }

            if (request.Scope == G5Scope.Global)
            {
                if (!await HasGlobalRoleAsync(connection, transaction, request.UserId, cancellationToken))
                {
                    throw G5Exception.RoleForbidden();
                }
            }
            else
            {
                var branchId = await ResolveBranchAsync(
                    connection,
                    transaction,
                    request,
                    user,
                    cancellationToken);

                if (branchId is not { } resolvedBranchId)
                {
                    throw G5Exception.BranchAccessDenied();
                }

                var hasStaffRole = await HasBranchRoleAsync(
                    connection,
                    transaction,
                    request.UserId,
                    cancellationToken);

                var hasCustomerRole = request.AllowCustomerMembership &&
                                      await HasCustomerRoleAsync(
                                          connection,
                                          transaction,
                                          request.UserId,
                                          cancellationToken);

                var hasCustomerMembership = hasCustomerRole &&
                                            request.CustomerId is { } membershipCustomerId &&
                                            await HasCustomerMembershipAsync(
                                                connection,
                                                transaction,
                                                membershipCustomerId,
                                                request.UserId,
                                                cancellationToken);

                if (request.AllowCustomerMembership &&
                    !hasStaffRole &&
                    hasCustomerRole &&
                    !hasCustomerMembership)
                {
                    throw G5Exception.CustomerAccessDenied();
                }

                var isCustomerSelfService = CustomerAccessPolicy.IsCustomerSelfService(
                    request.AllowCustomerMembership,
                    hasStaffRole,
                    hasCustomerRole,
                    hasCustomerMembership);

                if (!CustomerAccessPolicy.IsAuthorized(hasStaffRole, isCustomerSelfService))
                {
                    throw G5Exception.RoleForbidden();
                }

                var hasBranchAccess = false;

                if (!isCustomerSelfService)
                {
                    var accessScope = await ReadBranchAccessAsync(
                        connection,
                        transaction,
                        request.UserId,
                        resolvedBranchId,
                        cancellationToken);

                    hasBranchAccess = accessScope is BranchAccessState.Allowed;
                }

                if (!CustomerAccessPolicy.CanUseBranch(isCustomerSelfService, hasBranchAccess))
                {
                    throw G5Exception.BranchAccessDenied();
                }

                var branchActive = await ReadBranchForShareAsync(
                    connection,
                    transaction,
                    resolvedBranchId,
                    cancellationToken);

                if (branchActive != true)
                {
                    throw G5Exception.BranchInactive();
                }

                effectiveRequest = request with { BranchId = resolvedBranchId };
            }

            await ExecuteAsync(connection, transaction, "SET LOCAL lock_timeout = 0", cancellationToken);
            preAdvisoryPhase = false;

            var lockKey = _lockKeyStrategy.Compute(effectiveRequest);

            if (!await TryAdvisoryLockAsync(connection, transaction, lockKey, cancellationToken))
            {
                throw G5Exception.KeyBusy();
            }

            var existing = await ReadRecordAsync(connection, transaction, effectiveRequest, cancellationToken);

            if (existing is { IsActive: true })
            {
                return await ReplayOrConflictAsync(transaction, existing, effectiveRequest, cancellationToken);
            }

            if (existing is not null)
            {
                await DeleteRecordAsync(connection, transaction, existing.Id, cancellationToken);
            }

            await ExecuteAsync(connection, transaction, "SAVEPOINT g5_business", cancellationToken);

            var execution = await ExecuteBusinessAsync(
                connection,
                transaction,
                effectiveRequest,
                command,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new G5Response(
                execution.Outcome.StatusCode,
                execution.Outcome.Body,
                execution.Outcome.Headers,
                execution.Replayed);
        }
        catch (PostgresException exception) when (
            preAdvisoryPhase &&
            exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            await SafeRollbackAsync(transaction);
            throw G5Exception.ConcurrentUpdate();
        }
        catch
        {
            await SafeRollbackAsync(transaction);
            throw;
        }
    }

    private async Task<G5Response> ReplayOrConflictAsync(
        DbTransaction transaction,
        IdempotencyRecordRow record,
        G5CommandRequest request,
        CancellationToken cancellationToken)
    {
        if (!record.Fingerprint.AsSpan().SequenceEqual(request.Fingerprint))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw G5Exception.KeyConflict();
        }

        await transaction.RollbackAsync(cancellationToken);

        return new G5Response(
            record.ResponseStatus,
            record.ResponseBody,
            DeserializeHeaders(record.ResponseHeaders),
            Replayed: true);
    }

    private async Task<BusinessExecutionResult> ExecuteBusinessAsync(
        DbConnection connection,
        DbTransaction transaction,
        G5CommandRequest request,
        Func<CancellationToken, Task<G5CommandOutcome>> command,
        CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await command(cancellationToken);
            ValidateOutcome(outcome);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await InsertRecordAsync(connection, transaction, request, outcome, cancellationToken);
            return new BusinessExecutionResult(outcome, Replayed: false);
        }
        catch (Exception exception) when (IsG5UniqueViolation(exception))
        {
            await ExecuteAsync(connection, transaction, "ROLLBACK TO SAVEPOINT g5_business", cancellationToken);
            _dbContext.ChangeTracker.Clear();

            var existing = await ReadRecordAsync(connection, transaction, request, cancellationToken);

            if (existing is { IsActive: true })
            {
                if (!existing.Fingerprint.AsSpan().SequenceEqual(request.Fingerprint))
                {
                    throw G5Exception.KeyConflict();
                }

                return new BusinessExecutionResult(
                    new G5CommandOutcome(
                        existing.ResponseStatus,
                        existing.ResponseBody,
                        DeserializeHeaders(existing.ResponseHeaders),
                        null,
                        null),
                    Replayed: true);
            }

            if (existing is null)
            {
                throw G5Exception.Internal("The idempotency record disappeared after a uniqueness conflict.");
            }

            await DeleteRecordAsync(connection, transaction, existing.Id, cancellationToken);
            await ExecuteAsync(connection, transaction, "SAVEPOINT g5_retry", cancellationToken);

            try
            {
                var retryOutcome = await command(cancellationToken);
                ValidateOutcome(retryOutcome);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await InsertRecordAsync(connection, transaction, request, retryOutcome, cancellationToken);
                return new BusinessExecutionResult(retryOutcome, Replayed: false);
            }
            catch (Exception retryException) when (IsG5UniqueViolation(retryException))
            {
                await ExecuteAsync(connection, transaction, "ROLLBACK TO SAVEPOINT g5_retry", cancellationToken);
                _dbContext.ChangeTracker.Clear();
                throw G5Exception.Internal("The idempotency record could not be stored after a retry.");
            }
        }
    }

    private sealed record BusinessExecutionResult(G5CommandOutcome Outcome, bool Replayed);

    private static void ValidateRequest(G5CommandRequest request)
    {
        if (request.KeyHash.Length != 32 || request.Fingerprint.Length != 32)
        {
            throw G5Exception.Validation("The idempotency key or fingerprint has an invalid length.");
        }

        if (request.Scope == G5Scope.Global && request.BranchId is not null)
        {
            throw G5Exception.Validation("A global idempotency request cannot carry a branch.");
        }

        if (string.IsNullOrEmpty(request.Endpoint) || request.Endpoint.Length > 2048)
        {
            throw G5Exception.Validation("The endpoint is invalid for the idempotency record.");
        }
    }

    private static void ValidateOutcome(G5CommandOutcome outcome)
    {
        if (outcome.StatusCode is < 200 or > 299)
        {
            throw G5Exception.Internal("Only successful responses can be stored for idempotent commands.");
        }

        if (outcome.Body.Length > MaximumResponseBodyBytes)
        {
            throw G5Exception.Internal("The idempotent response body exceeds 64 KiB.");
        }

        if ((outcome.ResourceType is null) != (outcome.ResourceId is null))
        {
            throw G5Exception.Internal("The idempotent response resource type and id must be provided together.");
        }

        foreach (var header in outcome.Headers)
        {
            if (!AllowedResponseHeaders.Contains(header.Name))
            {
                throw G5Exception.Internal($"The response header '{header.Name}' cannot be stored.");
            }

            if (header.Name.Contains('\r') || header.Name.Contains('\n') ||
                header.Value.Contains('\r') || header.Value.Contains('\n'))
            {
                throw G5Exception.Internal("A stored response header contains a prohibited character.");
            }
        }
    }

    private static bool IsG5UniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres &&
                postgres.SqlState == PostgresErrorCodes.UniqueViolation &&
                postgres.ConstraintName is { } constraint &&
                G5UniqueIndexes.Contains(constraint))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task ExecuteAsync(
        DbConnection connection,
        DbTransaction transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<UserLockRow?> ReadUserForShareAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT status, branch_id FROM users WHERE id = @user_id FOR SHARE";
        AddParameter(command, "user_id", userId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new UserLockRow(
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetGuid(1));
    }

    private static async Task<Guid?> ResolveBranchAsync(
        DbConnection connection,
        DbTransaction transaction,
        G5CommandRequest request,
        UserLockRow user,
        CancellationToken cancellationToken)
    {
        if (request.CustomerId is { } customerId)
        {
            return await ReadCustomerBranchForShareAsync(
                connection,
                transaction,
                customerId,
                cancellationToken);
        }

        if (request.ServiceRequestId is { } serviceRequestId)
        {
            return await ReadServiceRequestBranchForShareAsync(
                connection,
                transaction,
                serviceRequestId,
                cancellationToken);
        }

        if (request.WorkOrderId is { } workOrderId)
        {
            return await ReadWorkOrderBranchForShareAsync(
                connection,
                transaction,
                workOrderId,
                cancellationToken);
        }

        return request.BranchId ?? user.BranchId;
    }

    private static async Task<Guid?> ReadCustomerBranchForShareAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT branch_id FROM customers WHERE id = @customer_id FOR SHARE";
        AddParameter(command, "customer_id", customerId);

        var value = await command.ExecuteScalarAsync(cancellationToken);

        if (value is null or DBNull)
        {
            throw G5Exception.NotFound("Customer was not found.");
        }

        return (Guid)value;
    }

    private static async Task<Guid?> ReadServiceRequestBranchForShareAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid serviceRequestId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT customer.branch_id
            FROM service_requests AS service_request
            INNER JOIN customers AS customer ON customer.id = service_request.customer_id
            WHERE service_request.id = @service_request_id
            FOR SHARE OF customer
            """;
        AddParameter(command, "service_request_id", serviceRequestId);

        var value = await command.ExecuteScalarAsync(cancellationToken);

        if (value is null or DBNull)
        {
            throw G5Exception.NotFound("Service request was not found.");
        }

        return (Guid)value;
    }

    private static async Task<Guid?> ReadWorkOrderBranchForShareAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid workOrderId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT customer.branch_id
            FROM work_orders AS work_order
            INNER JOIN service_requests AS service_request ON service_request.id = work_order.service_request_id
            INNER JOIN customers AS customer ON customer.id = service_request.customer_id
            WHERE work_order.id = @work_order_id
            FOR SHARE OF customer
            """;
        AddParameter(command, "work_order_id", workOrderId);

        var value = await command.ExecuteScalarAsync(cancellationToken);

        if (value is null or DBNull)
        {
            throw G5Exception.NotFound("Work order was not found.");
        }

        return (Guid)value;
    }

    private static async Task<bool> HasGlobalRoleAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM user_roles AS user_role
                INNER JOIN roles AS role ON role.id = user_role.role_id
                WHERE user_role.user_id = @user_id
                  AND role.code = 'ADMINISTRATOR'
            )
            """;
        AddParameter(command, "user_id", userId);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<bool> HasBranchRoleAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM user_roles AS user_role
                INNER JOIN roles AS role ON role.id = user_role.role_id
                WHERE user_role.user_id = @user_id
                  AND role.code IN ('ADMINISTRATOR', 'DISPATCHER', 'TECHNICIAN', 'WAREHOUSEMANAGER', 'MANAGER')
            )
            """;
        AddParameter(command, "user_id", userId);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<bool> HasCustomerRoleAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM user_roles AS user_role
                INNER JOIN roles AS role ON role.id = user_role.role_id
                WHERE user_role.user_id = @user_id
                  AND role.code = 'CUSTOMER'
            )
            """;
        AddParameter(command, "user_id", userId);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<bool> HasCustomerMembershipAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid customerId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM customer_user_accounts
                WHERE customer_id = @customer_id AND user_id = @user_id
            )
            """;
        AddParameter(command, "customer_id", customerId);
        AddParameter(command, "user_id", userId);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<BranchAccessState> ReadBranchAccessAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid userId,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT access_scope
            FROM user_branch_access
            WHERE user_id = @user_id AND branch_id = @branch_id
            """;
        AddParameter(command, "user_id", userId);
        AddParameter(command, "branch_id", branchId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return BranchAccessState.Missing;
        }

        return reader.IsDBNull(0) ? BranchAccessState.Allowed : BranchAccessState.Scoped;
    }

    private static async Task<bool?> ReadBranchForShareAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT is_active FROM branches WHERE id = @branch_id FOR SHARE";
        AddParameter(command, "branch_id", branchId);

        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : (bool)value;
    }

    private static async Task<bool> TryAdvisoryLockAsync(
        DbConnection connection,
        DbTransaction transaction,
        long lockKey,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT pg_try_advisory_xact_lock(@lock_key)";
        AddParameter(command, "lock_key", lockKey);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<IdempotencyRecordRow?> ReadRecordAsync(
        DbConnection connection,
        DbTransaction transaction,
        G5CommandRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT id,
                   fingerprint,
                   response_status,
                   response_body,
                   response_headers::text,
                   expires_at > clock_timestamp() AS is_active
            FROM client_idempotency_records
            WHERE user_id = @user_id
              AND scope_kind = @scope_kind
              AND branch_id IS NOT DISTINCT FROM @branch_id
              AND method = 'POST'
              AND endpoint = @endpoint
              AND key_hash = @key_hash
            """;
        AddParameter(command, "user_id", request.UserId);
        AddParameter(command, "scope_kind", request.Scope == G5Scope.Branch ? "BRANCH" : "GLOBAL");
        AddParameter(command, "branch_id", request.BranchId);
        AddParameter(command, "endpoint", request.Endpoint);
        AddParameter(command, "key_hash", request.KeyHash);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new IdempotencyRecordRow(
            reader.GetGuid(0),
            reader.GetFieldValue<byte[]>(1),
            reader.GetInt32(2),
            reader.GetFieldValue<byte[]>(3),
            reader.GetString(4),
            reader.GetBoolean(5));
    }

    private static async Task DeleteRecordAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM client_idempotency_records WHERE id = @id";
        AddParameter(command, "id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertRecordAsync(
        DbConnection connection,
        DbTransaction transaction,
        G5CommandRequest request,
        G5CommandOutcome outcome,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO client_idempotency_records
                (id, user_id, scope_kind, branch_id, method, endpoint, key_hash, fingerprint,
                 response_status, response_body, response_headers, resource_type, resource_id,
                 created_at, expires_at)
            SELECT @id, @user_id, @scope_kind, @branch_id, 'POST', @endpoint, @key_hash, @fingerprint,
                   @response_status, @response_body, CAST(@response_headers AS jsonb), @resource_type, @resource_id,
                   clock.ts, clock.ts + interval '168 hours'
            FROM (SELECT clock_timestamp() AS ts) AS clock
            """;
        AddParameter(command, "id", Guid.NewGuid());
        AddParameter(command, "user_id", request.UserId);
        AddParameter(command, "scope_kind", request.Scope == G5Scope.Branch ? "BRANCH" : "GLOBAL");
        AddParameter(command, "branch_id", request.BranchId);
        AddParameter(command, "endpoint", request.Endpoint);
        AddParameter(command, "key_hash", request.KeyHash);
        AddParameter(command, "fingerprint", request.Fingerprint);
        AddParameter(command, "response_status", outcome.StatusCode);
        AddParameter(command, "response_body", outcome.Body);
        AddParameter(command, "response_headers", SerializeHeaders(outcome.Headers));
        AddParameter(command, "resource_type", outcome.ResourceType);
        AddParameter(command, "resource_id", outcome.ResourceId);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string SerializeHeaders(IReadOnlyList<G5Header> headers) =>
        JsonSerializer.Serialize(headers.Select(header => new
        {
            name = header.Name,
            value = header.Value
        }));

    private static IReadOnlyList<G5Header> DeserializeHeaders(string json)
    {
        using var document = JsonDocument.Parse(json);
        var headers = new List<G5Header>();

        foreach (var element in document.RootElement.EnumerateArray())
        {
            var name = element.GetProperty("name").GetString();
            var value = element.GetProperty("value").GetString();

            if (name is not null && value is not null && AllowedResponseHeaders.Contains(name))
            {
                headers.Add(new G5Header(name, value));
            }
        }

        return headers;
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }

    private static async Task SafeRollbackAsync(DbTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // The original operation failure is more useful than a rollback failure.
        }
    }

    private sealed record UserLockRow(string Status, Guid? BranchId);

    private sealed record IdempotencyRecordRow(
        Guid Id,
        byte[] Fingerprint,
        int ResponseStatus,
        byte[] ResponseBody,
        string ResponseHeaders,
        bool IsActive);

    private enum BranchAccessState
    {
        Missing,
        Scoped,
        Allowed
    }
}


