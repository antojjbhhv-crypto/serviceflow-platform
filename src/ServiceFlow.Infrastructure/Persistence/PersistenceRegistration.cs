using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Application.Abstractions.Persistence;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Infrastructure.Attachments;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence.Repositories.Equipment;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.Application.Operations;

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
            throw new InvalidOperationException(
                "A PostgreSQL connection string is required. Persisted ASP.NET Core Identity does not support an in-memory fallback.");
        }

        services.Configure<IdentityOptions>(options =>
            options.Stores.SchemaVersion = IdentitySchemaVersions.Version2);

        services.AddDbContext<ServiceFlowDbContext>((serviceProvider, options) =>
        {
            options
                .UseNpgsql(connectionString, builder =>
                    builder.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
                .UseApplicationServiceProvider(serviceProvider);
        });

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<TransactionHelper>();
        services.AddScoped<ITransactionRunner, EfTransactionRunner>();
        services.AddScoped<IEquipmentCategoryRepository, EquipmentCategoryRepository>();
        services.AddScoped<IEquipmentModelRepository, EquipmentModelRepository>();
        services.AddScoped<IOperationsRepository, OperationsRepository>();
        var bufferMinutes = configuration.GetValue<int?>("Scheduling:BufferMinutes") ?? 30;
        var travelTimeMinutes = configuration.GetValue<int?>("Scheduling:TravelTimeMinutes") ?? 0;
        if (bufferMinutes < 0 || travelTimeMinutes is < 0 or > 60)
        {
            throw new InvalidOperationException(
                "Scheduling:BufferMinutes must be non-negative and Scheduling:TravelTimeMinutes must be between 0 and 60.");
        }

        services.AddSingleton(new SchedulingOptions
        {
            BufferMinutes = bufferMinutes,
            TravelTimeMinutes = travelTimeMinutes
        });
        services.AddScoped<OperationsService>();
        services.AddSingleton<IAttachmentStore>(_ =>
            new LocalAttachmentStore(configuration["Attachments:StoragePath"]));
        services.AddScoped<AttachmentService>();
        services.AddSingleton<IG5LockKeyStrategy>(DefaultG5LockKeyStrategy.Instance);
        services.AddScoped<G5IdempotencyService>();
        services.AddScoped<BranchAccessService>();

        return services;
    }
}

