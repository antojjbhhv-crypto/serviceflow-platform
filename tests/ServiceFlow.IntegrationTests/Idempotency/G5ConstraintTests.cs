using System.Text;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5ConstraintTests
{
    [Theory]
    [InlineData("{\"n\":1e400}")]
    [InlineData("{\"n\":NaN}")]
    [InlineData("{\"n\":Infinity}")]
    public void Non_finite_or_out_of_range_numbers_are_rejected(string json)
    {
        Assert.Throws<G5Exception>(() => CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Unicode_strings_are_not_nfc_normalized_but_escapes_are_canonicalized()
    {
        var composed = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"s\":\"é\"}"));
        var decomposed = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"s\":\"e\\u0301\"}"));
        var escaped = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"s\":\"\\u00e9\"}"));

        Assert.NotEqual(composed, decomposed);
        Assert.Equal(composed, escaped);
    }

    [PostgresFact]
    public async Task Direct_duplicate_record_is_rejected_by_unique_index()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-direct-duplicate-01");
        await harness.ExecuteAsync(request);

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO client_idempotency_records
                (id, user_id, scope_kind, branch_id, method, endpoint, key_hash, fingerprint,
                 response_status, response_body, response_headers, resource_type, resource_id,
                 created_at, expires_at)
            SELECT gen_random_uuid(), user_id, scope_kind, branch_id, method, endpoint, key_hash, fingerprint,
                   response_status, response_body, response_headers, resource_type, resource_id,
                   created_at, expires_at
            FROM client_idempotency_records
            LIMIT 1
            """,
            connection);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
    }

    [PostgresFact]
    public async Task Deleting_referenced_user_or_branch_is_restricted()
    {
        await using var harness = await G5Harness.CreateAsync();
        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using var branchDelete = new NpgsqlCommand("DELETE FROM branches WHERE id = @id", connection);
        branchDelete.Parameters.AddWithValue("id", harness.BranchId);
        var branchException = await Assert.ThrowsAsync<PostgresException>(() => branchDelete.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.RestrictViolation, branchException.SqlState);

        await using var userDelete = new NpgsqlCommand("DELETE FROM users WHERE id = @id", connection);
        userDelete.Parameters.AddWithValue("id", harness.UserId);
        var userException = await Assert.ThrowsAsync<PostgresException>(() => userDelete.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.RestrictViolation, userException.SqlState);
    }

    [PostgresFact]
    public async Task Cleanup_removes_only_expired_records()
    {
        await using var harness = await G5Harness.CreateAsync();
        var active = harness.CreateRequest("g5-cleanup-active-0001");
        var expired = harness.CreateRequest("g5-cleanup-expired-001");
        await harness.ExecuteAsync(active);
        await harness.ExecuteAsync(expired);

        var beforeCustomers = await harness.CountCustomersAsync();
        var created = DateTimeOffset.UtcNow.AddHours(-169);
        var expires = created.AddHours(168);

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using (var expire = new NpgsqlCommand(
            "UPDATE client_idempotency_records SET created_at = @created, expires_at = @expires WHERE key_hash = @hash",
            connection))
        {
            expire.Parameters.AddWithValue("created", created);
            expire.Parameters.AddWithValue("expires", expires);
            expire.Parameters.AddWithValue("hash", expired.KeyHash);
            Assert.Equal(1, await expire.ExecuteNonQueryAsync());
        }

        await using (var audit = new NpgsqlCommand(
            "INSERT INTO audit_logs (id, user_id, action, entity_type, entity_id, details, created_at) VALUES (gen_random_uuid(), @user, 'CleanupProbe', 'Customer', @entity, 'probe', now())",
            connection))
        {
            audit.Parameters.AddWithValue("user", harness.UserId);
            audit.Parameters.AddWithValue("entity", harness.CustomerId);
            await audit.ExecuteNonQueryAsync();
        }

        await using (var cleanup = new NpgsqlCommand(
            "DELETE FROM client_idempotency_records WHERE expires_at <= clock_timestamp()",
            connection))
        {
            Assert.Equal(1, await cleanup.ExecuteNonQueryAsync());
        }

        Assert.Equal(1, await harness.CountRecordsAsync());
        Assert.Equal(beforeCustomers, await harness.CountCustomersAsync());

        await using var auditCount = new NpgsqlCommand("SELECT count(*)::int FROM audit_logs", connection);
        Assert.Equal(1, (int)(await auditCount.ExecuteScalarAsync() ?? 0));
    }

    [PostgresFact]
    public async Task Endpoint_length_constraint_accepts_2048_bytes_and_rejects_2049()
    {
        await using var harness = await G5Harness.CreateAsync();
        await harness.ExecuteAsync(harness.CreateRequest("g5-endpoint-length-01"));

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await UpdateEndpointAsync(connection, new string('a', 2048), expectSuccess: true);
        await UpdateEndpointAsync(connection, new string('a', 2049), expectSuccess: false);
        await UpdateEndpointAsync(connection, string.Empty, expectSuccess: false);

        await UpdateEndpointAsync(connection, new string('é', 1024), expectSuccess: true);
        await UpdateEndpointAsync(connection, new string('é', 1024) + "a", expectSuccess: false);
    }

    private static async Task UpdateEndpointAsync(
        NpgsqlConnection connection,
        string endpoint,
        bool expectSuccess)
    {
        await using var update = new NpgsqlCommand(
            "UPDATE client_idempotency_records SET endpoint = @endpoint",
            connection);
        update.Parameters.AddWithValue("endpoint", endpoint);

        if (expectSuccess)
        {
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
            return;
        }

        var exception = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }
}
