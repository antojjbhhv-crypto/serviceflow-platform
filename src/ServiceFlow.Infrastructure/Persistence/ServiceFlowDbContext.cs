using Microsoft.EntityFrameworkCore;

namespace ServiceFlow.Infrastructure.Persistence;

public sealed class ServiceFlowDbContext : DbContext
{
    public ServiceFlowDbContext(DbContextOptions<ServiceFlowDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ServiceFlowDbContext).Assembly);
    }
}
