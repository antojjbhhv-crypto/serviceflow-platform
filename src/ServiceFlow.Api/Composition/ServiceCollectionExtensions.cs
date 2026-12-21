using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ServiceFlow.Api.Authentication;
using ServiceFlow.Api.Context;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Infrastructure;
using ServiceFlow.Integration.OneC;

namespace ServiceFlow.Api.Composition;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddServiceFlow(this IServiceCollection services)
    {
        AddApplication(services);
        services.AddInfrastructure();

        services.AddServiceFlowAuthentication();
        services.AddHealthChecks()
            .AddCheck<Health.DatabaseHealthCheck>("database", tags: new[] { "ready" });

        return services;
    }

    private static void AddApplication(IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        services.AddScoped<EquipmentCatalogService>();
    }
}
