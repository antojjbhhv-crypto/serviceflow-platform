using ServiceFlow.Application.Operations;

namespace ServiceFlow.Api.Audit;

public sealed class AuditRetentionService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AuditRetentionService> _logger;

    public AuditRetentionService(
        IServiceScopeFactory scopeFactory,
        ILogger<AuditRetentionService> logger)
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
                var service = scope.ServiceProvider.GetRequiredService<OperationsService>();
                var result = await service.PurgeExpiredAuditLogsAsync(stoppingToken);

                if (result.Deleted > 0)
                {
                    _logger.LogInformation(
                        "Purged {Count} expired audit log records.",
                        result.Deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    "Audit retention purge failed: {ExceptionType}.",
                    exception.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
