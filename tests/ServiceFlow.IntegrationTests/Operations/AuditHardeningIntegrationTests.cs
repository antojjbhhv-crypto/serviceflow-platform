using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class AuditHardeningIntegrationTests
{
    [PostgresFact]
    public async Task Audit_log_persists_request_id_and_is_append_only()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();

        Guid customerId;
        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   JsonSerializer.Serialize(new
                   {
                       name = "Audit Customer " + tag,
                       contactPerson = "Owner",
                       phone = "+1",
                       email = "audit-" + tag + "@test",
                       address = "Address"
                   }),
                   "audit-customer-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            customerId = document.RootElement.GetProperty("id").GetGuid();
        }

        // 1. Every audit row written by the command carries a non-empty request_id (32 hex chars).
        Guid auditId;
        string requestId;
        await using (var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new Npgsql.NpgsqlCommand(
                $"SELECT id::text, request_id FROM audit_logs WHERE action = 'customer.created' AND entity_id = '{customerId}'",
                connection);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "customer.created audit row is missing");
            auditId = Guid.Parse(reader.GetString(0));
            requestId = reader.GetString(1);
        }

        Assert.False(string.IsNullOrWhiteSpace(requestId));
        Assert.Equal(32, requestId.Length);

        // 2. The audit API exposes requestId.
        using (var response = await harness.Admin.GetAsync("/api/v1/audit?page=1&pageSize=50"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var entry = document.RootElement.EnumerateArray()
                .Single(item => item.GetProperty("id").GetGuid() == auditId);
            Assert.Equal(requestId, entry.GetProperty("requestId").GetString());
            Assert.Equal("customer.created", entry.GetProperty("action").GetString());
        }

        // 3. Append-only: UPDATE and DELETE are rejected by the database trigger (SQLSTATE 55000).
        Assert.Equal("55000", await CaptureSqlStateAsync(harness,
            $"UPDATE audit_logs SET details = 'tampered' WHERE id = '{auditId}'"));
        Assert.Equal("55000", await CaptureSqlStateAsync(harness,
            $"DELETE FROM audit_logs WHERE id = '{auditId}'"));

        await using (var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new Npgsql.NpgsqlCommand(
                $"SELECT action, details FROM audit_logs WHERE id = '{auditId}'", connection);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("customer.created", reader.GetString(0));
            Assert.DoesNotContain("tampered", reader.GetString(1), StringComparison.Ordinal);
        }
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

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
