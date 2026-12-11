using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Api.Authentication;
using ServiceFlow.Api.Context;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Infrastructure;
using ServiceFlow.Integration.OneC;

namespace ServiceFlow.Api.Composition;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddServiceFlow(this IServiceCollection services)
    {
        AddApplication(services);
        services.AddInfrastructure();
        services.AddOneCIntegration();
        services.AddServiceFlowAuthentication();
        services.AddHealthChecks();

        return services;
    }

    private static void AddApplication(IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
    }
}
