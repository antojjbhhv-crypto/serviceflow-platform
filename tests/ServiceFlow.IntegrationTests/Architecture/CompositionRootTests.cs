using System.Reflection;
using Xunit;

namespace ServiceFlow.IntegrationTests.Architecture;

public sealed class CompositionRootTests
{
    private static readonly string[] AssemblyNames =
    {
        "ServiceFlow.Domain",
        "ServiceFlow.Application",
        "ServiceFlow.Infrastructure",
        "ServiceFlow.Integration.OneC",
        "ServiceFlow.Api"
    };

    [Fact]
    public void AddServiceFlow_IsDeclaredOnlyInApi()
    {
        var method = FindServiceCollectionExtension("AddServiceFlow");

        Assert.Equal("ServiceFlow.Api", method.DeclaringType!.Assembly.GetName().Name);
    }

    [Fact]
    public void AddInfrastructure_IsDeclaredInInfrastructure()
    {
        var method = FindServiceCollectionExtension("AddInfrastructure");

        Assert.Equal("ServiceFlow.Infrastructure", method.DeclaringType!.Assembly.GetName().Name);
    }

    [Fact]
    public void AddOneCIntegration_IsDeclaredInIntegrationOneC()
    {
        var method = FindServiceCollectionExtension("AddOneCIntegration");

        Assert.Equal("ServiceFlow.Integration.OneC", method.DeclaringType!.Assembly.GetName().Name);
    }

    private static MethodInfo FindServiceCollectionExtension(string name)
    {
        var methods = AssemblyNames
            .Select(Assembly.Load)
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method =>
                method.Name == name &&
                method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType.FullName == "Microsoft.Extensions.DependencyInjection.IServiceCollection")
            .ToArray();

        return Assert.Single(methods);
    }
}
