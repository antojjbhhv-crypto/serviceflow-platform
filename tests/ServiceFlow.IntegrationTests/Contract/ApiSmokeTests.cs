using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ServiceFlow.IntegrationTests.Contract;

public sealed class ApiSmokeTests
{
    [Fact]
    public async Task Health_endpoint_responds_200_without_database()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", (await response.Content.ReadAsStringAsync()).Trim());
    }

    [Fact]
    public async Task Openapi_skeleton_endpoint_returns_valid_json_with_core_paths()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/health", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/csrf", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/logout", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/me", out _));
    }

    [Fact]
    public async Task Csrf_endpoint_issues_token_and_unsafe_request_without_csrf_is_rejected()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        using var csrf = await client.GetAsync("/api/v1/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, csrf.StatusCode);

        using (var document = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync()))
        {
            Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("token").GetString()));
        }

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login");
        login.Content = new StringContent("{\"userName\":\"missing\",\"password\":\"missing\",\"rememberMe\":false}", System.Text.Encoding.UTF8, "application/json");

        using var rejected = await client.SendAsync(login);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var errorDocument = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.Equal("validation_error", errorDocument.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Protected_endpoints_require_authentication()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using (var customers = await client.GetAsync("/api/v1/customers"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, customers.StatusCode);
        }

        using (var me = await client.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        }
    }

    [Fact]
    public async Task Health_live_responds_200_without_database_and_ready_reports_unhealthy()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using (var live = await client.GetAsync("/health/live"))
        {
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            Assert.Equal("Healthy", (await live.Content.ReadAsStringAsync()).Trim());
        }

        using (var ready = await client.GetAsync("/health/ready"))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
            Assert.Equal("Unhealthy", (await ready.Content.ReadAsStringAsync()).Trim());
        }
    }

    private static WebApplicationFactory<Program> CreateFactory() => new SmokeApplicationFactory();

    private sealed class SmokeApplicationFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("S1Testing");
            builder.UseSetting(
                "ConnectionStrings:ServiceFlow",
                "Host=127.0.0.1;Port=1;Database=serviceflow_s1_smoke;Username=serviceflow;Password=none;Timeout=1");
            builder.UseSetting("Database:AutoMigrate", "false");
        }
    }
}
