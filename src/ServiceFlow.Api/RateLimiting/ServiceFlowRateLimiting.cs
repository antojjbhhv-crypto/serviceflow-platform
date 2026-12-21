using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using ServiceFlow.Api.Errors;

namespace ServiceFlow.Api.RateLimiting;

/// <summary>
/// S8.4 API hardening: request rate limiting. The global limiter protects every
/// /api request with a fixed window partitioned by the authenticated user id,
/// falling back to the client IP address for anonymous requests. The login
/// endpoint is excluded from the global limiter and uses its own per-IP policy
/// (RateLimiting:Login). Health and OpenAPI endpoints are never limited.
/// Limits are configured with RateLimiting:Enabled, RateLimiting:Api:* and
/// RateLimiting:Login:*; a rejection returns 429 in the unified ApiError shape.
/// </summary>
public static class ServiceFlowRateLimiting
{
    public const string LoginPolicyName = "login";

    public const string ApiSection = "RateLimiting:Api";

    public const string LoginSection = "RateLimiting:Login";

    public static void Configure(RateLimiterOptions options, IConfiguration configuration)
    {
        var enabled = configuration.GetValue("RateLimiting:Enabled", true);
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, cancellationToken) =>
        {
            var http = context.HttpContext;
            if (http.Response.HasStarted)
            {
                return;
            }

            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    .ToString(CultureInfo.InvariantCulture);
            }

            http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            http.Response.ContentType = "application/json";
            await http.Response.WriteAsJsonAsync(
                ApiErrorFactory.TooManyRequests(http.TraceIdentifier),
                cancellationToken: cancellationToken);
        };

        if (!enabled)
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                _ => RateLimitPartition.GetNoLimiter("disabled"));
            return;
        }

        var apiPermit = Math.Max(1, configuration.GetValue($"{ApiSection}:PermitLimit", 600));
        var apiWindowSeconds = Math.Max(1, configuration.GetValue($"{ApiSection}:WindowSeconds", 60));
        var loginPermit = Math.Max(1, configuration.GetValue($"{LoginSection}:PermitLimit", 20));
        var loginWindowSeconds = Math.Max(1, configuration.GetValue($"{LoginSection}:WindowSeconds", 60));

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            var path = context.Request.Path;
            if (!path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                return RateLimitPartition.GetNoLimiter("non-api");
            }

            if (path.StartsWithSegments("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase))
            {
                return RateLimitPartition.GetNoLimiter("login-policy");
            }

            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var key = userId is not null
                ? "user:" + userId
                : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = apiPermit,
                Window = TimeSpan.FromSeconds(apiWindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        });

        options.AddPolicy(LoginPolicyName, context =>
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter("login:" + ip, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginPermit,
                Window = TimeSpan.FromSeconds(loginWindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        });
    }
}
