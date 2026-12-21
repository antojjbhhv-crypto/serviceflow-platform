using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class EfTransactionRunnerRetryTests
{
    private static readonly Guid ProbeId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [PostgresFact]
    public async Task Serialization_failure_retries_the_whole_use_case_and_commits_once()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        var runner = new EfTransactionRunner(context);
        var attempts = 0;

        var result = await runner.ExecuteAsync(async token =>
        {
            attempts++;
            await InsertProbeAsync(context, token);
            if (attempts == 1)
            {
                await RaiseAsync(context, "40001", token);
            }

            return attempts;
        });

        Assert.Equal(2, result);
        Assert.Equal(1, await CountProbesAsync(context));
    }

    [PostgresFact]
    public async Task Deadlock_failure_is_retried()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        var runner = new EfTransactionRunner(context);
        var attempts = 0;

        var result = await runner.ExecuteAsync(async token =>
        {
            attempts++;
            await InsertProbeAsync(context, token);
            if (attempts == 1)
            {
                await RaiseAsync(context, "40P01", token);
            }

            return attempts;
        });

        Assert.Equal(2, result);
        Assert.Equal(1, await CountProbesAsync(context));
    }

    [PostgresFact]
    public async Task Non_transient_failure_is_not_retried_and_is_rolled_back()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        var runner = new EfTransactionRunner(context);
        var attempts = 0;

        var exception = await Assert.ThrowsAsync<PostgresException>(() => runner.ExecuteAsync(async token =>
        {
            attempts++;
            await InsertProbeAsync(context, token);
            await RaiseAsync(context, "23514", token);
            return attempts;
        }));

        Assert.Equal("23514", exception.SqlState);
        Assert.Equal(1, attempts);
        Assert.Equal(0, await CountProbesAsync(context));
    }

    [PostgresFact]
    public async Task Retry_exhaustion_rethrows_after_max_attempts()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        var runner = new EfTransactionRunner(context);
        var attempts = 0;

        var exception = await Assert.ThrowsAsync<PostgresException>(() => runner.ExecuteAsync(async token =>
        {
            attempts++;
            await InsertProbeAsync(context, token);
            await RaiseAsync(context, "40001", token);
            return attempts;
        }));

        Assert.Equal("40001", exception.SqlState);
        Assert.Equal(EfTransactionRunner.MaxAttempts, attempts);
        Assert.Equal(0, await CountProbesAsync(context));
    }

    private static Task InsertProbeAsync(ServiceFlowDbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO audit_logs (id, user_id, action, entity_type, entity_id, details, created_at)
             VALUES ({ProbeId}, NULL, 'probe', 'RetryProbe', {ProbeId}, '', now())
             """,
            cancellationToken);

    private static Task RaiseAsync(ServiceFlowDbContext context, string sqlState, CancellationToken cancellationToken)
    {
        var sql = "DO $$ BEGIN RAISE EXCEPTION 'simulated transient failure' USING ERRCODE = '"
            + sqlState
            + "'; END $$;";
        return context.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }

    private static Task<int> CountProbesAsync(ServiceFlowDbContext context) =>
        context.Database.SqlQueryRaw<int>(
                """SELECT count(*)::int AS "Value" FROM audit_logs WHERE id = '11111111-2222-3333-4444-555555555555'""")
            .SingleAsync();
}
