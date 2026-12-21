using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Api.Health;

/// <summary>
/// Readiness health check (S8.4): verifies that the ServiceFlow database accepts
/// a trivial query. It is tagged "ready" and therefore excluded from /health and
/// /health/live, which must stay dependency-free.
/// </summary>
public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly ServiceFlowDbContext _dbContext;

    public DatabaseHealthCheck(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _dbContext.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
            return HealthCheckResult.Healthy("Database is reachable.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Database is not reachable.", exception);
        }
    }
}
