using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Application.Operations;

namespace ServiceFlow.Integration.OneC;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOneCIntegration(this IServiceCollection services) =>
        AddOneCIntegration(services, baseUrl: null);

    public static IServiceCollection AddOneCIntegration(
        this IServiceCollection services,
        string? baseUrl,
        string? token = null,
        int timeoutSeconds = 10)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            services.AddSingleton<IInventoryClient, InMemoryInventoryClient>();
            return services;
        }

        services.AddHttpClient<IInventoryClient, OneCInventoryClient>(client =>
        {
            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/", UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 120));
            if (!string.IsNullOrWhiteSpace(token))
            {
                client.DefaultRequestHeaders.Add("X-ServiceFlow-Token", token.Trim());
            }
        });

        return services;
    }
}
