using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Application.Abstractions.Persistence;

namespace ServiceFlow.Infrastructure.Persistence;

public sealed class EfTransactionRunner : ITransactionRunner
{
    public const int MaxAttempts = 3;

    private readonly ServiceFlowDbContext _dbContext;

    public EfTransactionRunner(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.CurrentTransaction is not null)
        {
            var ambientResult = await operation(cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return ambientResult;
        }

        for (var attempt = 1; ; attempt++)
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            try
            {
                var result = await operation(cancellationToken);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return result;
            }
            catch (Exception operationException) when (attempt < MaxAttempts && IsTransientCommitFailure(operationException))
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // The transaction is already aborted; the retry starts a new one.
                }

                // M2 12.4: repeat the whole use case in a new transaction with freshly
                // loaded aggregates, not only the last SaveChanges.
                _dbContext.ChangeTracker.Clear();
            }
            catch (Exception operationException)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch (Exception rollbackException)
                {
                    operationException.Data["TransactionRollbackException"] = rollbackException;
                }

                throw;
            }
        }
    }

    private static bool IsTransientCommitFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is DbUpdateConcurrencyException)
            {
                return true;
            }

            if (current is PostgresException postgresException &&
                postgresException.SqlState is "40001" or "40P01")
            {
                return true;
            }
        }

        return false;
    }
}
