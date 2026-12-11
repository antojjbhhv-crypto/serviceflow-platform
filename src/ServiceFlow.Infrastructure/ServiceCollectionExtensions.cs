using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Application.Abstractions.Time;
using ServiceFlow.Infrastructure.Time;

namespace ServiceFlow.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();

        return services;
    }
}
