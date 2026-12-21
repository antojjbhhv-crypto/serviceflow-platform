using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ServiceFlow.Infrastructure.Persistence;

public sealed class ServiceFlowDbContextFactory : IDesignTimeDbContextFactory<ServiceFlowDbContext>
{
    public ServiceFlowDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("SERVICEFLOW_CONNECTION");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set SERVICEFLOW_CONNECTION to a PostgreSQL connection string before running EF Core commands.");
        }

        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql(connectionString, builder =>
                builder.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        return new ServiceFlowDbContext(options);
    }
}
