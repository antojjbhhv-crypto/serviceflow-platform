using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Npgsql;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class S85S86IntegrationTests
{
    [PostgresFact]
    public async Task Attachment_upload_list_download_delete_and_audit()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var (_, requestId) = await CreateCustomerAndRequestAsync(harness, tag);
        var pdf = new byte[1_200_000];
        Encoding.ASCII.GetBytes("%PDF-1.4\n").CopyTo(pdf, 0);

        Guid attachmentId;
        using (var response = await UploadAsync(harness.Admin, "ServiceRequest", requestId, pdf, "report.pdf", "application/pdf"))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            attachmentId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("ServiceRequest", document.RootElement.GetProperty("entityType").GetString());
            Assert.Equal(requestId, document.RootElement.GetProperty("entityId").GetGuid());
            Assert.Equal("report.pdf", document.RootElement.GetProperty("fileName").GetString());
            Assert.Equal("application/pdf", document.RootElement.GetProperty("contentType").GetString());
            Assert.Equal(pdf.Length, document.RootElement.GetProperty("sizeBytes").GetInt32());
            Assert.Equal(harness.AdminUserId, document.RootElement.GetProperty("uploadedBy").GetGuid());
        }

        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE action = 'attachment.uploaded' AND entity_id = '{attachmentId}'"));
        Assert.NotEmpty(Directory.GetFiles(harness.AttachmentsPath));

        using (var list = await harness.Admin.GetAsync($"/api/v1/attachments?entityType=ServiceRequest&entityId={requestId}"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.Single(document.RootElement.EnumerateArray());
        }

        using (var content = await harness.Admin.GetAsync($"/api/v1/attachments/{attachmentId}/content"))
        {
            Assert.Equal(HttpStatusCode.OK, content.StatusCode);
            Assert.Equal("application/pdf", content.Content.Headers.ContentType?.MediaType);
            Assert.Equal(pdf, await content.Content.ReadAsByteArrayAsync());
        }

        using (var delete = await harness.Admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/attachments/{attachmentId}")))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        using (var missing = await harness.Admin.GetAsync($"/api/v1/attachments/{attachmentId}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE action = 'attachment.deleted' AND entity_id = '{attachmentId}'"));
        Assert.Empty(Directory.GetFiles(harness.AttachmentsPath));
    }

    [PostgresFact]
    public async Task Attachment_validation_and_access_rules()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var (customerId, requestId) = await CreateCustomerAndRequestAsync(harness, tag);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n");

        using (var wrongType = await UploadAsync(harness.Admin, "ServiceRequest", requestId, Encoding.UTF8.GetBytes("plain text"), "note.txt", "text/plain"))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, wrongType.StatusCode);
            Assert.Equal("unsupported_media_type", await ErrorCodeAsync(wrongType));
        }

        var tooLarge = new byte[(10 * 1024 * 1024) + 1];
        Encoding.ASCII.GetBytes("%PDF-1.4\n").CopyTo(tooLarge, 0);
        using (var large = await UploadAsync(harness.Admin, "ServiceRequest", requestId, tooLarge, "large.pdf", "application/pdf"))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
            Assert.Equal("payload_too_large", await ErrorCodeAsync(large));
        }

        using (var badName = await UploadAsync(harness.Admin, "ServiceRequest", requestId, pdf, "../evil.pdf", "application/pdf"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badName.StatusCode);
        }

        using (var anonymous = new HttpClient())
        {
            // Anonymous client uses the harness factory without cookies.
            using var client = harness.CreateAnonymousClient();
            using var request = BuildUpload("ServiceRequest", requestId, pdf, "a.pdf", "application/pdf");
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var customerName = "s85-customer-" + tag;
        var customerUserId = await harness.CreateUserAsync(customerName, "Customer", grantBranchAccess: false);
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customer_user_accounts (user_id, customer_id, contact_id, status, created_at)
             VALUES ('{customerUserId}', '{customerId}', NULL, 'ACTIVE', now());
             """);
        using (var customer = await harness.SignInAsync(customerName))
        {
            using var own = await UploadAsync(customer, "ServiceRequest", requestId, pdf, "own.pdf", "application/pdf");
            Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        }

        var otherTag = NewTag();
        var (_, otherRequestId) = await CreateCustomerAndRequestAsync(harness, otherTag);
        using (var customer = await harness.SignInAsync(customerName))
        {
            using var foreign = await UploadAsync(customer, "ServiceRequest", otherRequestId, pdf, "foreign.pdf", "application/pdf");
            Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        }

        var managerName = "s85-manager-" + tag;
        await harness.CreateUserAsync(managerName, "Manager", grantBranchAccess: true);
        using (var manager = await harness.SignInAsync(managerName))
        {
            using var forbidden = await UploadAsync(manager, "ServiceRequest", requestId, pdf, "manager.pdf", "application/pdf");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            using var readList = await manager.GetAsync($"/api/v1/attachments?entityType=ServiceRequest&entityId={requestId}");
            Assert.Equal(HttpStatusCode.OK, readList.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Audit_retention_purge_deletes_only_expired_rows_and_trigger_stays_append_only()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var oldId = Guid.NewGuid();
        var recentId = Guid.NewGuid();
        var blockedOldId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO audit_logs (id, user_id, action, entity_type, entity_id, details, request_id, created_at)
             VALUES
               ('{oldId}', NULL, 'test.old', 'Test', '{Guid.NewGuid()}', 'old', '', now() - interval '25 months'),
               ('{recentId}', NULL, 'test.recent', 'Test', '{Guid.NewGuid()}', 'recent', '', now() - interval '1 day'),
               ('{blockedOldId}', NULL, 'test.old.blocked', 'Test', '{Guid.NewGuid()}', 'blocked', '', now() - interval '26 months');
             """);

        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/audit/retention/purge", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(2, document.RootElement.GetProperty("deleted").GetInt32());
        }

        Assert.Equal(0, await ScalarIntAsync(harness.ConnectionString, $"SELECT count(*)::int FROM audit_logs WHERE id = '{oldId}'"));
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString, $"SELECT count(*)::int FROM audit_logs WHERE id = '{recentId}'"));
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            "SELECT count(*)::int FROM audit_logs WHERE action = 'audit.retention_purged'"));

        Assert.Equal("55000", await CaptureSqlStateAsync(harness, $"DELETE FROM audit_logs WHERE id = '{recentId}'"));
        Assert.Equal("55000", await CaptureSqlStateAsync(harness, $"UPDATE audit_logs SET details = 'tampered' WHERE id = '{recentId}'"));
        Assert.Equal("55000", await CaptureSqlStateAsync(harness,
            $"INSERT INTO audit_logs (id, user_id, action, entity_type, entity_id, details, request_id, created_at) VALUES ('{Guid.NewGuid()}', NULL, 'test.old2', 'Test', '{Guid.NewGuid()}', 'old2', '', now() - interval '25 months'); DELETE FROM audit_logs WHERE action = 'test.old2'"));
    }

    [PostgresFact]
    public async Task Customer_anonymization_keeps_audit_logs_and_masks_pii_in_responses()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(harness, tag, "Ivan Petrov", "ivan.petrov@example.test", "+7 999 123-45-67", "Moscow, Tverskaya 1");

        using (var contactResponse = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/contacts",
                   JsonSerializer.Serialize(new
                   {
                       fullName = "Maria Petrova",
                       email = "maria@example.test",
                       phone = "+7 999 765-43-21",
                       position = "Head",
                       isPrimary = true
                   }),
                   "s86-contact-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, contactResponse.StatusCode);
        }

        var technicianName = "s86-tech-" + tag;
        await harness.CreateUserAsync(technicianName, "Technician", grantBranchAccess: true);
        using (var technician = await harness.SignInAsync(technicianName))
        {
            using var masked = await technician.GetAsync($"/api/v1/customers/{customerId}");
            Assert.Equal(HttpStatusCode.OK, masked.StatusCode);
            using var document = JsonDocument.Parse(await masked.Content.ReadAsStringAsync());
            Assert.Equal("I***", document.RootElement.GetProperty("contactPerson").GetString());
            Assert.Equal("i***@example.test", document.RootElement.GetProperty("email").GetString());
            Assert.Equal("***4567", document.RootElement.GetProperty("phone").GetString());
            Assert.Equal("***", document.RootElement.GetProperty("address").GetString());

            using var contacts = await technician.GetAsync($"/api/v1/customers/{customerId}/contacts");
            using var contactsDocument = JsonDocument.Parse(await contacts.Content.ReadAsStringAsync());
            var contact = contactsDocument.RootElement.EnumerateArray().Single();
            Assert.Equal("M***", contact.GetProperty("fullName").GetString());
            Assert.Equal("m***@example.test", contact.GetProperty("email").GetString());
            Assert.Equal("***4321", contact.GetProperty("phone").GetString());
        }

        using (var adminRead = await harness.Admin.GetAsync($"/api/v1/customers/{customerId}"))
        {
            using var document = JsonDocument.Parse(await adminRead.Content.ReadAsStringAsync());
            Assert.Equal("Ivan Petrov", document.RootElement.GetProperty("contactPerson").GetString());
            Assert.Equal("ivan.petrov@example.test", document.RootElement.GetProperty("email").GetString());
        }

        using (var early = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/anonymize",
                   JsonSerializer.Serialize(new { reason = "Data subject request" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        }

        using (var deactivate = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/deactivate",
                   JsonSerializer.Serialize(new { reason = "Closing" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        }

        using (var archive = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/archive",
                   JsonSerializer.Serialize(new { reason = "Customer requested closure" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        }

        var auditBefore = await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_id = '{customerId}'");
        Assert.True(auditBefore >= 3);

        using (var anonymize = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/anonymize",
                   JsonSerializer.Serialize(new { reason = "Data subject request" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, anonymize.StatusCode);
            using var document = JsonDocument.Parse(await anonymize.Content.ReadAsStringAsync());
            var root = document.RootElement;
            Assert.StartsWith("Anonymized customer ", root.GetProperty("name").GetString());
            Assert.Equal(string.Empty, root.GetProperty("contactPerson").GetString());
            Assert.Equal(string.Empty, root.GetProperty("phone").GetString());
            Assert.Equal(string.Empty, root.GetProperty("email").GetString());
            Assert.Equal(string.Empty, root.GetProperty("address").GetString());
            Assert.Equal(harness.AdminUserId, root.GetProperty("anonymizedBy").GetGuid());
            Assert.NotEqual(JsonValueKind.Null, root.GetProperty("anonymizedAt").ValueKind);
        }

        Assert.Equal("Anonymized contact", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT full_name FROM customer_contacts WHERE customer_id = '{customerId}'"));
        Assert.Equal("INACTIVE", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM customer_contacts WHERE customer_id = '{customerId}'"));
        Assert.Equal(0, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM customer_contacts WHERE customer_id = '{customerId}' AND (email <> '' OR phone <> '' OR full_name <> 'Anonymized contact')"));
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE action = 'customer.anonymized' AND entity_id = '{customerId}'"));
        Assert.Equal(auditBefore, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_id = '{customerId}' AND action <> 'customer.anonymized'"));

        using (var repeat = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/anonymize",
                   JsonSerializer.Serialize(new { reason = "Again" }),
                   key: null)))
        {
            Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        }

        var logs = harness.Logs.Snapshot();
        Assert.DoesNotContain(logs, entry => entry.Contains("ivan.petrov@example.test", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains("9991234567", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Audit_endpoint_masks_contact_pii_for_manager_and_audit_persists_masked_names()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(
            harness, tag, "Owner", "owner-" + tag + "@example.test", "+1", "Address");

        string contactId;
        using (var contact = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/customers/{customerId}/contacts",
                   JsonSerializer.Serialize(new
                   {
                       fullName = "Secret Contact",
                       email = "secret.contact@example.test",
                       phone = "+15550101010",
                       position = "Manager",
                       isPrimary = true
                   }),
                   "s86-contact-" + tag)))
        {
            Assert.Equal(HttpStatusCode.Created, contact.StatusCode);
            using var document = JsonDocument.Parse(await contact.Content.ReadAsStringAsync());
            contactId = document.RootElement.GetProperty("id").GetString() ?? string.Empty;
        }

        var storedDetails = await ScalarStringAsync(
            harness.ConnectionString,
            $"SELECT details FROM audit_logs WHERE action = 'contact.created' AND entity_id = '{contactId}'");
        Assert.DoesNotContain("Secret Contact", storedDetails, StringComparison.Ordinal);
        Assert.Contains("S***", storedDetails, StringComparison.Ordinal);

        var managerName = "s86-manager-" + tag;
        await harness.CreateUserAsync(managerName, "Manager", grantBranchAccess: true);
        using (var manager = await harness.SignInAsync(managerName))
        using (var response = await manager.GetAsync("/api/v1/audit?page=1&pageSize=200"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Secret Contact", body, StringComparison.Ordinal);
            Assert.DoesNotContain("secret.contact@example.test", body, StringComparison.Ordinal);
            Assert.Contains("contact.created", body, StringComparison.Ordinal);
        }
    }

    private static async Task<(Guid CustomerId, Guid RequestId)> CreateCustomerAndRequestAsync(G5HttpHarness harness, string tag)
    {
        var customerId = await CreateCustomerAsync(harness, tag, "Owner", "owner-" + tag + "@example.test", "+1", "Address");
        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'S85 Asset', 'Acme', 'M-{tag}', 'SN-{tag}', NULL, NULL, 'HQ', '', 'ACTIVE', now());
             """);
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/requests",
            JsonSerializer.Serialize(new
            {
                customerId,
                assetId,
                description = "Attachment test request " + tag,
                priority = "Normal"
            }),
            "s85-request-" + tag));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (customerId, document.RootElement.GetProperty("id").GetGuid());
    }

    private static async Task<Guid> CreateCustomerAsync(
        G5HttpHarness harness,
        string tag,
        string contactPerson,
        string email,
        string phone,
        string address)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/customers",
            JsonSerializer.Serialize(new
            {
                name = "S85 Customer " + tag,
                contactPerson,
                phone,
                email,
                address
            }),
            "s85-customer-" + tag));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static HttpRequestMessage BuildUpload(
        string entityType,
        Guid entityId,
        byte[] content,
        string fileName,
        string contentType)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/attachments");
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(entityType), "entityType");
        form.Add(new StringContent(entityId.ToString()), "entityId");
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        request.Content = form;
        return request;
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        G5HttpSession session,
        string entityType,
        Guid entityId,
        byte[] content,
        string fileName,
        string contentType)
    {
        using var request = BuildUpload(entityType, entityId, content, fileName, contentType);
        return await session.SendAsync(request);
    }

    private static async Task<string> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("error").GetProperty("code").GetString() ?? string.Empty;
    }

    private static async Task<int> ScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }

    private static async Task<string> CaptureSqlStateAsync(G5HttpHarness harness, string sql)
    {
        try
        {
            await harness.ExecuteSqlAsync(sql);
            return string.Empty;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
