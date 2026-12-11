using Xunit;

namespace ServiceFlow.IntegrationTests.Architecture;

public sealed class ProjectReferenceArchitectureTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyCollection<string>> Allowed =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            ["ServiceFlow.Domain"] = Array.Empty<string>(),
            ["ServiceFlow.Application"] = new[] { "ServiceFlow.Domain" },
            ["ServiceFlow.Infrastructure"] = new[] { "ServiceFlow.Application", "ServiceFlow.Domain" },
            ["ServiceFlow.Integration.OneC"] = new[] { "ServiceFlow.Application", "ServiceFlow.Domain" },
            ["ServiceFlow.Api"] = new[] { "ServiceFlow.Application", "ServiceFlow.Infrastructure", "ServiceFlow.Integration.OneC" },
            ["ServiceFlow.UnitTests"] = new[] { "ServiceFlow.Domain", "ServiceFlow.Application", "ServiceFlow.Integration.OneC" },
            ["ServiceFlow.IntegrationTests"] = new[]
            {
                "ServiceFlow.Api",
                "ServiceFlow.Application",
                "ServiceFlow.Domain",
                "ServiceFlow.Infrastructure",
                "ServiceFlow.Integration.OneC"
            }
        };

    [Fact]
    public void ProjectGraph_MatchesApprovedDependencies()
    {
        var graph = ProjectGraph.Load(RepositoryPaths.Root);
        var violations = ProjectGraphRules.Validate(graph.References, Allowed);

        Assert.Equal(7, graph.References.Count);
        Assert.Empty(violations);
    }

    [Fact]
    public void Domain_HasNoProjectReferences()
    {
        var graph = ProjectGraph.Load(RepositoryPaths.Root);

        Assert.Empty(graph.References["ServiceFlow.Domain"]);
    }

    [Fact]
    public void Api_DoesNotReferenceDomainDirectly()
    {
        var graph = ProjectGraph.Load(RepositoryPaths.Root);

        Assert.DoesNotContain("ServiceFlow.Domain", graph.References["ServiceFlow.Api"]);
    }

    [Fact]
    public void InfrastructureAndOneC_AreIndependent()
    {
        var graph = ProjectGraph.Load(RepositoryPaths.Root);

        Assert.DoesNotContain("ServiceFlow.Integration.OneC", graph.References["ServiceFlow.Infrastructure"]);
        Assert.DoesNotContain("ServiceFlow.Infrastructure", graph.References["ServiceFlow.Integration.OneC"]);
    }

    [Fact]
    public void ProductionProjects_DoNotReferenceTests()
    {
        var graph = ProjectGraph.Load(RepositoryPaths.Root);
        var productionProjects = Allowed.Keys.Where(name => !name.Contains("Tests", StringComparison.Ordinal));

        foreach (var project in productionProjects)
        {
            var testReferences = graph.References[project]
                .Where(reference => reference.EndsWith("Tests", StringComparison.Ordinal))
                .ToArray();

            Assert.Empty(testReferences);
        }
    }

    [Fact]
    public void ForbiddenReference_IsDetected()
    {
        var actual = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            ["ServiceFlow.Domain"] = new[] { "ServiceFlow.Application" },
            ["ServiceFlow.Application"] = Allowed["ServiceFlow.Application"],
            ["ServiceFlow.Infrastructure"] = Allowed["ServiceFlow.Infrastructure"],
            ["ServiceFlow.Integration.OneC"] = Allowed["ServiceFlow.Integration.OneC"],
            ["ServiceFlow.Api"] = Allowed["ServiceFlow.Api"],
            ["ServiceFlow.UnitTests"] = Allowed["ServiceFlow.UnitTests"],
            ["ServiceFlow.IntegrationTests"] = Allowed["ServiceFlow.IntegrationTests"]
        };

        var violations = ProjectGraphRules.Validate(actual, Allowed);

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Domain -> ServiceFlow.Application", StringComparison.Ordinal));
    }
}
