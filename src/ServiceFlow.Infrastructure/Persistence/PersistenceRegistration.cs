using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Application.Abstractions.Persistence;

namespace ServiceFlow.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static IServiceCollection AddServiceFlowPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ServiceFlow");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = configuration["SERVICEFLOW_CONNECTION"];
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return services;
        }

        services.AddDbContext<ServiceFlowDbContext>(options =>
            options.UseNpgsql(connectionString, builder =>
                builder.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<TransactionHelper>();

        return services;
    }
}
