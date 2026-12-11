namespace ServiceFlow.Infrastructure.Persistence;

public sealed class TransactionHelper
{
    private readonly ServiceFlowDbContext _dbContext;

    public TransactionHelper(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var result = await operation(cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return result;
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
