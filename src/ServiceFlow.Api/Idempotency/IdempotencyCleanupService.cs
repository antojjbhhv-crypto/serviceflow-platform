using Microsoft.EntityFrameworkCore;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Api.Idempotency;

public sealed class IdempotencyCleanupService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IdempotencyCleanupService> _logger;

    public IdempotencyCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<IdempotencyCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
                var deleted = await dbContext.Database.ExecuteSqlRawAsync(
                    "DELETE FROM client_idempotency_records WHERE expires_at <= clock_timestamp()",
                    stoppingToken);

                if (deleted > 0)
                {
                    _logger.LogInformation(
                        "Removed {Count} expired idempotency records.",
                        deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Idempotency cleanup failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
