using System.Text.Json;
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
        Assert.True(paths.TryGetProperty("/api/v1/auth/login", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/logout", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/me", out _));
        Assert.True(paths.TryGetProperty("/api/v1/auth/csrf", out _));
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
