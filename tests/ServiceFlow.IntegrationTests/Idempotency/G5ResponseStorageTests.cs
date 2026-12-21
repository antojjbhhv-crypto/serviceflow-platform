using System.Text;
using Npgsql;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5ResponseStorageTests
{
    [PostgresFact]
    public async Task Non_success_outcome_rolls_back_business_change_and_saves_no_record()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        foreach (var status in new[] { 400, 422 })
        {
            var request = harness.CreateRequest($"g5-non-success-key-{status}");
            var exception = await Assert.ThrowsAsync<G5Exception>(() =>
                harness.ExecuteAsync(request, async context =>
                {
                    await harness.InsertCustomerAsync(context, "Rolled back");
                    throw new G5Exception(status, "validation_error", "Test validation failure");
                }));

            Assert.Equal(status, exception.StatusCode);
            Assert.Equal("validation_error", exception.Code);
        }

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Oversized_response_rolls_back_business_change_and_saves_no_record()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-oversized-key-001");
        var before = await harness.CountCustomersAsync();

        var exception = await Assert.ThrowsAsync<G5Exception>(() =>
            harness.ExecuteAsync(request, async context =>
            {
                await harness.InsertCustomerAsync(context, "Rolled back");
                return new G5CommandOutcome(
                    201,
                    new byte[65_537],
                    Array.Empty<G5Header>(),
                    null,
                    null);
            }));

        Assert.Equal(500, exception.StatusCode);
        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Forbidden_header_and_partial_resource_are_rejected()
    {
        await using var harness = await G5Harness.CreateAsync();
        var before = await harness.CountCustomersAsync();

        foreach (var headerName in new[]
                 {
                     "Set-Cookie", "Date", "Server", "Connection", "Content-Length", "Transfer-Encoding"
                 })
        {
            var request = harness.CreateRequest($"g5-forbidden-{headerName}-0001");
            var exception = await Assert.ThrowsAsync<G5Exception>(() =>
                harness.ExecuteAsync(request, context => Task.FromResult(new G5CommandOutcome(
                    201,
                    Encoding.UTF8.GetBytes("{\"ok\":true}"),
                    new[] { new G5Header(headerName, "value") },
                    null,
                    null))));
            Assert.Equal(500, exception.StatusCode);
        }

        foreach (var (headerName, headerValue) in new[]
                 {
                     ("ETag", "a\r\nb"),
                     ("Location", "a\nb")
                 })
        {
            var request = harness.CreateRequest($"g5-crlf-{headerName}-0000001");
            var exception = await Assert.ThrowsAsync<G5Exception>(() =>
                harness.ExecuteAsync(request, context => Task.FromResult(new G5CommandOutcome(
                    201,
                    Encoding.UTF8.GetBytes("{\"ok\":true}"),
                    new[] { new G5Header(headerName, headerValue) },
                    null,
                    null))));
            Assert.Equal(500, exception.StatusCode);
        }

        foreach (var (resourceType, resourceId) in new (string?, Guid?)[]
                 {
                     ("customer", null),
                     (null, Guid.NewGuid())
                 })
        {
            var request = harness.CreateRequest($"g5-partial-resource-{resourceType ?? "id"}-0001");
            var exception = await Assert.ThrowsAsync<G5Exception>(() =>
                harness.ExecuteAsync(request, context => Task.FromResult(new G5CommandOutcome(
                    201,
                    Encoding.UTF8.GetBytes("{\"ok\":true}"),
                    new[] { new G5Header("Content-Type", "application/json; charset=utf-8") },
                    resourceType,
                    resourceId))));
            Assert.Equal(500, exception.StatusCode);
        }

        Assert.Equal(before, await harness.CountCustomersAsync());
        Assert.Equal(0, await harness.CountRecordsAsync());
    }

    [PostgresFact]
    public async Task Replay_preserves_body_and_allowed_headers()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-replay-headers-001");

        var first = await harness.ExecuteAsync(request, async context =>
        {
            var outcome = await harness.InsertCustomerAsync(context, "Replay");
            var headers = outcome.Headers.Concat(new[] { new G5Header("ETag", "\"v1\"") }).ToList();
            return new G5CommandOutcome(200, outcome.Body, headers, outcome.ResourceType, outcome.ResourceId);
        });
        var second = await harness.ExecuteAsync(request);

        Assert.True(second.Replayed);
        Assert.Equal(first.StatusCode, second.StatusCode);
        Assert.Equal(200, second.StatusCode);
        Assert.Equal(first.Body, second.Body);
        Assert.Equal(
            first.Headers.Select(header => $"{header.Name}:{header.Value}"),
            second.Headers.Select(header => $"{header.Name}:{header.Value}"));
        Assert.Contains(second.Headers, header => header.Name == "ETag" && header.Value == "\"v1\"");
    }

    [PostgresFact]
    public async Task Response_status_check_and_expiry_are_enforced()
    {
        await using var harness = await G5Harness.CreateAsync();
        var request = harness.CreateRequest("g5-status-ttl-key-01");
        await harness.ExecuteAsync(request);

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using (var ttl = new NpgsqlCommand(
            "SELECT expires_at - created_at FROM client_idempotency_records",
            connection))
        {
            var value = (TimeSpan)(await ttl.ExecuteScalarAsync() ?? TimeSpan.Zero);
            Assert.Equal(TimeSpan.FromHours(168), value);
        }

        foreach (var invalid in new[] { 199, 300, 599 })
        {
            await using var update = new NpgsqlCommand(
                "UPDATE client_idempotency_records SET response_status = @status",
                connection);
            update.Parameters.AddWithValue("status", invalid);
            var exception = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        }

        foreach (var valid in new[] { 200, 299 })
        {
            await using var update = new NpgsqlCommand(
                "UPDATE client_idempotency_records SET response_status = @status",
                connection);
            update.Parameters.AddWithValue("status", valid);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }
    }

    [PostgresFact]
    public async Task Resource_pair_check_constraint_is_enforced_in_postgresql()
    {
        await using var harness = await G5Harness.CreateAsync();
        await harness.ExecuteAsync(harness.CreateRequest("g5-resource-check-01"));

        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        foreach (var sql in new[]
                 {
                     "UPDATE client_idempotency_records SET resource_type = 'customer', resource_id = NULL",
                     "UPDATE client_idempotency_records SET resource_type = NULL, resource_id = gen_random_uuid()"
                 })
        {
            await using var invalid = new NpgsqlCommand(sql, connection);
            var exception = await Assert.ThrowsAsync<PostgresException>(() => invalid.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
        }

        await using (var nullPair = new NpgsqlCommand(
            "UPDATE client_idempotency_records SET resource_type = NULL, resource_id = NULL",
            connection))
        {
            Assert.Equal(1, await nullPair.ExecuteNonQueryAsync());
        }

        await using (var filledPair = new NpgsqlCommand(
            "UPDATE client_idempotency_records SET resource_type = 'customer', resource_id = gen_random_uuid()",
            connection))
        {
            Assert.Equal(1, await filledPair.ExecuteNonQueryAsync());
        }
    }}
