using System.Reflection;
using Helpers;
using ServiceFlow.Application.Abstractions;
using ServiceFlow.Application.Common;
using ServiceFlow.Api.Customers;
using ServiceFlow.Application.Customers;
using ServiceFlow.Application.Customers.Contracts;
using ServiceFlow.Application.Equipment.Contracts;
using ServiceFlow.Domain.Customers;
using ServiceFlow.Domain.Costumers;
using ServiceFlow.Domain.SharedKernel;
using Xunit;

namespace ServiceFlow.IntegrationTests.Architecture;

public sealed class NamespaceArchitectureTests
{
    private static readonly string[] ProductionAssemblies =
    {
        "ServiceFlow.Domain",
        "ServiceFlow.Application",
        "ServiceFlow.Infrastructure",
        "ServiceFlow.Integration.OneC",
        "ServiceFlow.Api"
    };

    [Fact]
    public void ProductionAssemblies_DoNotViolateModuleBoundaries()
    {
        var assemblies = ProductionAssemblies.Select(Assembly.Load).ToArray();
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblies(assemblies);

        Assert.Empty(violations);
    }

    [Fact]
    public void DomainModule_UsingAnotherDomainModule_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(DomainCustomerFixture) });

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void DomainModule_UsingAnotherDomainModuleInMethodBody_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(typeof(IlBodyFixture).Assembly.Location);

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownDomainNamespace_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(UnknownDomainFixture) });

        Assert.Contains(violations, violation => violation.Contains("Unknown namespace", StringComparison.Ordinal));
    }

    [Fact]
    public void GenericMethodArgument_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(typeof(IlGenericMethodFixture).Assembly.Location);

        Assert.Contains(violations, violation =>
            violation.Contains("IlGenericMethodFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void GenericTypeConstraint_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(GenericConstraintFixture<>) });

        Assert.Contains(violations, violation =>
            violation.Contains("GenericConstraintFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void GenericMethodConstraint_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(GenericMethodConstraintFixture) });

        Assert.Contains(violations, violation =>
            violation.Contains("GenericMethodConstraintFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void GenericConstraintsInIl_AreDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(typeof(GenericConstraintFixture<>).Assembly.Location);

        Assert.Contains(violations, violation =>
            violation.Contains("GenericConstraintFixture", StringComparison.Ordinal) &&
            violation.Contains("generic constraint", StringComparison.Ordinal));
        Assert.Contains(violations, violation =>
            violation.Contains("GenericMethodConstraintFixture", StringComparison.Ordinal) &&
            violation.Contains("generic constraint", StringComparison.Ordinal));
    }

    [Fact]
    public void SharedKernel_UsingDomainModule_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(SharedKernelForbiddenFixture) });

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void SharedKernel_UsingSharedKernel_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(SharedKernelAllowedFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void ApplicationAbstractions_UsingModuleContract_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(AbstractionsForbiddenFixture) });

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Application.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationAbstractions_UsingSharedKernel_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(AbstractionsAllowedFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void ApplicationCommon_UsingModuleContract_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(CommonForbiddenFixture) });

        Assert.Contains(violations, violation => violation.Contains("ServiceFlow.Application.Customers", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationCommon_UsingAbstractions_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(CommonAllowedFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void SharedKernel_UsingExternalLibrary_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(SharedKernelExternalFixture) });

        Assert.Contains(violations, violation => violation.Contains("Mono.Cecil", StringComparison.Ordinal));
    }

    [Fact]
    public void SharedKernel_UsingBcl_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(SharedKernelBclFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void SharedKernel_ExternalDependencyInIl_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(typeof(SharedKernelIlExternalFixture).Assembly.Location);

        Assert.Contains(violations, violation =>
            violation.Contains("SharedKernelIlExternalFixture", StringComparison.Ordinal) &&
            violation.Contains("Mono.Cecil", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationAbstractions_UsingExternalLibrary_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(AbstractionsExternalFixture) });

        Assert.Contains(violations, violation => violation.Contains("Mono.Cecil", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationAbstractions_UsingBcl_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(AbstractionsBclFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void ApplicationCommon_UsingExternalLibrary_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(CommonExternalFixture) });

        Assert.Contains(violations, violation => violation.Contains("Mono.Cecil", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplicationCommon_UsingBcl_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(CommonBclFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void ThirdPartyTypeInDomainNamespace_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(FakeSharedKernelConsumer) }, true);

        Assert.Contains(violations, violation => violation.Contains("expected in ServiceFlow.Domain", StringComparison.Ordinal));
    }

    [Fact]
    public void SourceTypeOutsideRootNamespace_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(
            typeof(SourceOutsideNamespaceFixture).Assembly.Location,
            true,
            "ServiceFlow.Domain");

        Assert.Contains(violations, violation => violation.Contains("Helpers", StringComparison.Ordinal));
    }

    [Fact]
    public void ProductionTypes_AreOwnedByExpectedAssemblies()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[]
        {
            typeof(ProductionSharedKernelMarker),
            typeof(IProductionAbstractionsMarker),
            typeof(ProductionCommonMarker)
        }, true);

        Assert.Empty(violations);
    }

    [Fact]
    public void Api_UsingDomainTypeInProperty_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(ApiUsingDomainPropertyFixture) });

        Assert.Contains(violations, violation =>
            violation.Contains("ApiUsingDomainPropertyFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void Api_UsingDomainTypeInMethodBody_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(typeof(ApiUsingDomainInBodyFixture).Assembly.Location);

        Assert.Contains(violations, violation =>
            violation.Contains("ApiUsingDomainInBodyFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain", StringComparison.Ordinal));
    }

    [Fact]
    public void Api_UsingApplicationContract_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(ApiAllowedApplicationContractFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void Api_UsingDomainTypeOutsideApiNamespaceInProperty_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(
            typeof(ApiDomainBypassPropertyFixture).Assembly.Location,
            true,
            "ServiceFlow.Api");

        Assert.Contains(violations, violation =>
            violation.Contains("ApiDomainBypassPropertyFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain.Equipment", StringComparison.Ordinal));
    }

    [Fact]
    public void Api_UsingDomainTypeOutsideApiNamespaceInMethodBody_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeAssemblyIl(
            typeof(ApiDomainBypassBodyFixture).Assembly.Location,
            true,
            "ServiceFlow.Api");

        Assert.Contains(violations, violation =>
            violation.Contains("ApiDomainBypassBodyFixture", StringComparison.Ordinal) &&
            violation.Contains("ServiceFlow.Domain", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_UsingHttpClient_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(ApplicationHttpFixture) });

        Assert.Contains(violations, violation => violation.Contains("System.Net.Http", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_UsingInfrastructure_IsDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(ApplicationInfrastructureFixture) });

        Assert.Contains(violations, violation => violation.Contains("Infrastructure", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_UsingAnotherModuleContract_IsAllowed()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[] { typeof(ApplicationAllowedContractFixture) });

        Assert.Empty(violations);
    }

    [Fact]
    public void CyclicApplicationContracts_AreDetected()
    {
        var violations = ModuleArchitectureAnalyzer.AnalyzeTypes(new[]
        {
            typeof(ICustomerCycleFixture),
            typeof(IEquipmentCycleFixture)
        });

        Assert.Contains(violations, violation => violation.Contains("Cycle", StringComparison.Ordinal));
    }
}

