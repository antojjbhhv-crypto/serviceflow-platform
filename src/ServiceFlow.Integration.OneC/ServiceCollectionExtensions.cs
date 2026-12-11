using Microsoft.Extensions.DependencyInjection;

namespace ServiceFlow.Integration.OneC;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOneCIntegration(this IServiceCollection services)
    {
        return services;
    }
}
