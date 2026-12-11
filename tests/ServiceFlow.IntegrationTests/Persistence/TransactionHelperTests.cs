using Microsoft.EntityFrameworkCore;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class TransactionHelperTests
{
    [PostgresFact]
    public async Task Commits_when_operation_succeeds()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var helper = new TransactionHelper(context);

        var result = await helper.ExecuteAsync<int>(async cancellationToken =>
        {
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TABLE tx_probe_commit (id integer)",
                cancellationToken);

            return 42;
        });

        Assert.Equal(42, result);
        Assert.Equal(1, await CountProbeTablesAsync(context, "tx_probe_commit"));
    }

    [PostgresFact]
    public async Task Rolls_back_when_operation_throws()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var helper = new TransactionHelper(context);

        Func<CancellationToken, Task<int>> operation = async cancellationToken =>
        {
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TABLE tx_probe_rollback (id integer)",
                cancellationToken);

            throw new InvalidOperationException("force rollback");
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => helper.ExecuteAsync(operation));

        Assert.Equal(0, await CountProbeTablesAsync(context, "tx_probe_rollback"));
    }

    [PostgresFact]
    public async Task Preserves_operation_exception_when_rollback_fails()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var helper = new TransactionHelper(context);

        var operationException = new InvalidOperationException("force operation failure");

        var thrownException = await Assert.ThrowsAsync<InvalidOperationException>(
            () => helper.ExecuteAsync<int>(async cancellationToken =>
            {
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE tx_probe_rollback_failure (id integer)",
                    cancellationToken);

                // Deliberately close the connection before throwing so rollback is attempted
                // after the transaction's underlying connection has been closed.
                await context.Database.CloseConnectionAsync();
                throw operationException;
            }));

        Assert.Same(operationException, thrownException);
        Assert.True(thrownException.Data.Contains("TransactionRollbackException"));
        var rollbackException = Assert.IsAssignableFrom<Exception>(
            thrownException.Data["TransactionRollbackException"]);
        Assert.NotSame(operationException, rollbackException);

        await context.Database.OpenConnectionAsync();
        Assert.Equal(0, await CountProbeTablesAsync(context, "tx_probe_rollback_failure"));
    }

    private static Task<int> CountProbeTablesAsync(ServiceFlowDbContext context, string tableName) =>
        context.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name = {0}",
                tableName)
            .SingleAsync();
}
