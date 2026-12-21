using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceFlow.Infrastructure.Persistence;

public static class IdentityModelServiceProvider
{
    private static readonly IServiceProvider InstanceValue = new ServiceCollection()
        .Configure<IdentityOptions>(options =>
            options.Stores.SchemaVersion = IdentitySchemaVersions.Version2)
        .BuildServiceProvider();

    public static IServiceProvider Instance => InstanceValue;
}
