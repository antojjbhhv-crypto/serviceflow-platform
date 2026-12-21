using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Api.Errors;
using ServiceFlow.Api.OpenApi;
using Xunit;

namespace ServiceFlow.IntegrationTests.Contract;

public sealed class ApiContractTests
{
    [Fact]
    public void OpenApiSkeleton_IsValidAndContainsCorePaths()
    {
        using var document = JsonDocument.Parse(OpenApiSkeleton.Json);
        var paths = document.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/health", out _));
        Assert.True(paths.TryGetProperty("/health/live", out _));
        Assert.True(paths.TryGetProperty("/health/ready", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/logout", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/me", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/csrf", out _));
    }

    [Fact]
    public void OpenApiDocument_IsValid_and_operations_are_unique()
    {
        using var document = JsonDocument.Parse(OpenApiSkeleton.Json);
        Assert.Equal("3.1.0", document.RootElement.GetProperty("openapi").GetString());
        var operationIds = new List<string>();
        var operations = 0;

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                operations++;
                // Every operation carries a summary, a tag, a role declaration and a security declaration.
                Assert.False(string.IsNullOrWhiteSpace(method.Value.GetProperty("summary").GetString()));
                Assert.True(method.Value.TryGetProperty("x-allowed-roles", out _));
                Assert.True(method.Value.TryGetProperty("security", out _));
                Assert.True(method.Value.TryGetProperty("responses", out var responses));
                Assert.True(responses.EnumerateObject().Any(), $"{method.Name} {path.Name} has no responses");
                operationIds.Add(method.Value.GetProperty("operationId").GetString() ?? string.Empty);
            }
        }

        Assert.True(operations >= 100, $"Expected the complete document, found only {operations} operations.");
        Assert.Equal(operationIds.Count, operationIds.Distinct(StringComparer.Ordinal).Count());
        Assert.All(operationIds, id => Assert.Matches("^[a-z][A-Za-z0-9]*$", id));
    }

    [Fact]
    public void OpenApiDocument_CoversExactlyEveryMappedRoute()
    {
        using var factory = new SmokeFactory();
        _ = factory.CreateClient();
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();

        var mapped = new HashSet<string>(StringComparer.Ordinal);
        foreach (var endpoint in dataSource.Endpoints.OfType<RouteEndpoint>())
        {
            var raw = endpoint.RoutePattern.RawText;
            if (string.IsNullOrEmpty(raw))
            {
                continue;
            }

            var normalized = NormalizeRoute(raw);
            var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
            if (methods is null || methods.Count == 0)
            {
                // MapHealthChecks endpoints accept any HTTP method; the document lists them as GET.
                methods = normalized.StartsWith("/health", StringComparison.Ordinal)
                    ? new[] { "GET" }
                    : Array.Empty<string>();
            }

            if (methods.Count == 0)
            {
                continue;
            }

            if (!(normalized.StartsWith("/api/", StringComparison.Ordinal) ||
                  normalized.StartsWith("/health", StringComparison.Ordinal) ||
                  normalized.StartsWith("/openapi/", StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var method in methods)
            {
                mapped.Add(method.ToUpperInvariant() + " " + normalized);
            }
        }

        using var document = JsonDocument.Parse(OpenApiSkeleton.Json);
        var documented = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var method in path.Value.EnumerateObject())
            {
                documented.Add(method.Name.ToUpperInvariant() + " " + path.Name);
            }
        }

        var missingInDocument = mapped.Except(documented).OrderBy(item => item).ToArray();
        var extraInDocument = documented.Except(mapped).OrderBy(item => item).ToArray();

        Assert.True(missingInDocument.Length == 0, "Mapped routes missing from OpenAPI: " + string.Join(", ", missingInDocument));
        Assert.True(extraInDocument.Length == 0, "OpenAPI operations without a mapped route: " + string.Join(", ", extraInDocument));
        Assert.True(mapped.Count >= 100, $"Expected at least 100 mapped operations, found {mapped.Count}.");
    }

    private static string NormalizeRoute(string route) =>
        Regex.Replace(route, @"\{([^}:]+)(:[^}]*)?\}", "{$1}");

    private sealed class SmokeFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("S1Testing");
            builder.UseSetting(
                "ConnectionStrings:ServiceFlow",
                "Host=127.0.0.1;Port=1;Database=serviceflow_s1_contract;Username=serviceflow;Password=none;Timeout=1");
            builder.UseSetting("Database:AutoMigrate", "false");
        }
    }

    [Fact]
    public void ApiError_SerializesWithStableShape()
    {
        var response = ApiErrorFactory.Unauthorized("Authentication is required.", "trace-1");
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var error = document.RootElement.GetProperty("error");

        Assert.Equal("unauthorized", error.GetProperty("code").GetString());
        Assert.Equal("trace-1", error.GetProperty("traceId").GetString());
    }
}
