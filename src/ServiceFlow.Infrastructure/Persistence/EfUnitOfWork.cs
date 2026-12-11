using ServiceFlow.Application.Abstractions.Persistence;

namespace ServiceFlow.Infrastructure.Persistence;

public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly ServiceFlowDbContext _dbContext;

    public EfUnitOfWork(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _dbContext.SaveChangesAsync(cancellationToken);
}
