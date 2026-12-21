using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5HttpReplayTests
{
    [PostgresFact]
    public async Task Revoked_branch_access_before_replay_returns_403_without_stored_body()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string key = "g5-revoke-replay-00001";
        byte[] firstBody;

        using (var first = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            firstBody = await first.Content.ReadAsByteArrayAsync();
            Assert.NotNull(first.Headers.Location);
        }

        var customersBefore = await harness.CountAsync("customers");

        await harness.ExecuteSqlAsync(
            $"DELETE FROM user_branch_access WHERE user_id = '{harness.AdminUserId}' AND branch_id = '{harness.BranchId}'");

        using (var revoked = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
            Assert.Equal("branch_access_denied", await G5HttpRequestValidationTests.ReadErrorCodeAsync(revoked));
            Assert.Null(revoked.Headers.Location);
            var revokedBody = await revoked.Content.ReadAsByteArrayAsync();
            Assert.NotEqual(firstBody, revokedBody);

            using var document = JsonDocument.Parse(revokedBody);
            Assert.True(document.RootElement.TryGetProperty("error", out _));
        }

        Assert.Equal(customersBefore, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));

        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ('{harness.AdminUserId}', '{harness.BranchId}', NULL, now())
             """);

        using (var restored = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, restored.StatusCode);
            Assert.Equal("true", Assert.Single(restored.Headers.GetValues("Idempotency-Replayed")));
            Assert.Equal(firstBody, await restored.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(customersBefore, await harness.CountAsync("customers"));
    }

    [PostgresFact]
    public async Task Replay_creates_no_new_audit_outbox_or_domain_events()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string key = "g5-replay-effects-0001";
        byte[] firstBody;

        using (var first = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            firstBody = await first.Content.ReadAsByteArrayAsync();
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("audit_logs"));
        Assert.Equal(1, await harness.CountAsync("outbox_events"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            Assert.Equal(firstBody, await replay.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("audit_logs"));
        Assert.Equal(1, await harness.CountAsync("outbox_events"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));

        var otherBody = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());

        using (var conflict = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", otherBody, key)))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Equal("idempotency_key_conflict", await G5HttpRequestValidationTests.ReadErrorCodeAsync(conflict));
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("audit_logs"));
        Assert.Equal(1, await harness.CountAsync("outbox_events"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Catalog_create_endpoints_require_administrator_role()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        Guid categoryId;

        using (var category = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/equipment/categories",
                   G5HttpRequestValidationTests.CategoryBody("G5-HTTP-CATEGORY"),
                   "g5-category-admin-0001")))
        {
            Assert.Equal(HttpStatusCode.Created, category.StatusCode);
            using var document = JsonDocument.Parse(await category.Content.ReadAsStringAsync());
            categoryId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var model = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/equipment/models",
                   ModelBody(categoryId),
                   "g5-model-admin-0000001")))
        {
            Assert.Equal(HttpStatusCode.Created, model.StatusCode);
        }

        var recordsBefore = await harness.CountAsync("client_idempotency_records");
        var categoriesBefore = await harness.CountAsync("equipment_categories");
        var modelsBefore = await harness.CountAsync("equipment_models");

        foreach (var (role, slug) in new[] { ("Dispatcher", "dispatcher"), ("Manager", "manager"), ("Customer", "customer") })
        {
            var userName = "g5-http-" + slug;
            await harness.CreateUserAsync(userName, role);
            using var session = await harness.SignInAsync(userName);

            using (var deniedCategory = await session.SendAsync(G5HttpSession.CreatePost(
                       "/api/v1/equipment/categories",
                       G5HttpRequestValidationTests.CategoryBody("G5-DENIED-" + slug.ToUpperInvariant()),
                       "g5-category-" + slug + "-0001")))
            {
                Assert.Equal(HttpStatusCode.Forbidden, deniedCategory.StatusCode);
                Assert.Equal("role_forbidden", await G5HttpRequestValidationTests.ReadErrorCodeAsync(deniedCategory));
            }

            using (var deniedModel = await session.SendAsync(G5HttpSession.CreatePost(
                       "/api/v1/equipment/models",
                       ModelBody(categoryId),
                       "g5-model-" + slug + "-0000001")))
            {
                Assert.Equal(HttpStatusCode.Forbidden, deniedModel.StatusCode);
                Assert.Equal("role_forbidden", await G5HttpRequestValidationTests.ReadErrorCodeAsync(deniedModel));
            }
        }

        Assert.Equal(recordsBefore, await harness.CountAsync("client_idempotency_records"));
        Assert.Equal(categoriesBefore, await harness.CountAsync("equipment_categories"));
        Assert.Equal(modelsBefore, await harness.CountAsync("equipment_models"));
    }

    [PostgresFact]
    public async Task G5_commands_do_not_call_inventory_boundary()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string key = "g5-inventory-boundary-01";

        using (var created = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        using (var conflict = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag()),
                   key)))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        using (var category = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/equipment/categories",
                   G5HttpRequestValidationTests.CategoryBody("G5-INVENTORY-CHECK"),
                   "g5-inventory-category-1")))
        {
            Assert.Equal(HttpStatusCode.Created, category.StatusCode);
        }

        Assert.Equal(0, harness.InventoryCalls);
    }

    private static string ModelBody(Guid categoryId) => JsonSerializer.Serialize(new
    {
        categoryId,
        manufacturer = "G5 Manufacturer",
        modelName = "G5 Model",
        specifications = (string?)null
    });
}
