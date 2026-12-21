using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ServiceFlow.IntegrationTests.Contract;

public sealed class RateLimitingTests
{
    [Fact]
    public async Task Api_requests_are_limited_per_partition_and_return_unified_429()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:Api:PermitLimit"] = "3",
            ["RateLimiting:Api:WindowSeconds"] = "60"
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        for (var i = 0; i < 3; i++)
        {
            using var allowed = await client.GetAsync("/api/v1/auth/csrf");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.True(int.TryParse(retryAfter!.Single(), out var seconds) && seconds >= 1);

        using var document = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("too_many_requests", error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("traceId").GetString()));

        // Health endpoints are never rate limited.
        using (var health = await client.GetAsync("/health"))
        {
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        using (var live = await client.GetAsync("/health/live"))
        {
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        }

        // The limit window is per partition and the API stays limited for the same client.
        using var stillLimited = await client.GetAsync("/api/v1/customers");
        Assert.Equal(HttpStatusCode.TooManyRequests, stillLimited.StatusCode);
    }

    [Fact]
    public async Task Login_endpoint_uses_its_own_rate_limit_policy()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:Api:PermitLimit"] = "50",
            ["RateLimiting:Login:PermitLimit"] = "2",
            ["RateLimiting:Login:WindowSeconds"] = "60"
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        string csrfToken;
        using (var csrf = await client.GetAsync("/api/v1/auth/csrf"))
        {
            Assert.Equal(HttpStatusCode.OK, csrf.StatusCode);
            using var document = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync());
            csrfToken = document.RootElement.GetProperty("token").GetString() ?? string.Empty;
        }

        for (var i = 0; i < 2; i++)
        {
            // The smoke factory has no reachable database, so the first two login attempts
            // are rejected by the application (not by the limiter).
            using var attempt = await PostLoginAsync(client, csrfToken, "missing-user", "wrong-password");
            Assert.NotEqual(HttpStatusCode.TooManyRequests, attempt.StatusCode);
        }

        using var limited = await PostLoginAsync(client, csrfToken, "missing-user", "wrong-password");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var errorDocument = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
        Assert.Equal("too_many_requests", errorDocument.RootElement.GetProperty("error").GetProperty("code").GetString());

        // Non-login API requests keep working under the larger API limit.
        using var csrfAgain = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrfAgain.StatusCode);
    }

    [Fact]
    public async Task Rate_limiting_can_be_disabled_by_configuration()
    {
        using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "false",
            ["RateLimiting:Api:PermitLimit"] = "1"
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        for (var i = 0; i < 5; i++)
        {
            using var response = await client.GetAsync("/api/v1/auth/csrf");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private static async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string csrfToken, string userName, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login");
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", csrfToken);
        request.Content = new StringContent(
            JsonSerializer.Serialize(new { userName, password, rememberMe = false }),
            Encoding.UTF8,
            "application/json");
        return await client.SendAsync(request);
    }

    private static WebApplicationFactory<Program> CreateFactory(Dictionary<string, string?> settings) =>
        new RateLimitFactory(settings);

    private sealed class RateLimitFactory : WebApplicationFactory<Program>
    {
        private readonly Dictionary<string, string?> _settings;

        public RateLimitFactory(Dictionary<string, string?> settings)
        {
            _settings = settings;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("S1Testing");
            builder.UseSetting(
                "ConnectionStrings:ServiceFlow",
                "Host=127.0.0.1;Port=1;Database=serviceflow_s1_rate_limit;Username=serviceflow;Password=none;Timeout=1");
            builder.UseSetting("Database:AutoMigrate", "false");
            foreach (var (key, value) in _settings)
            {
                if (value is not null)
                {
                    builder.UseSetting(key, value);
                }
            }
        }
    }
}
