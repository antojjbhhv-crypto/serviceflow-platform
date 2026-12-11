namespace ServiceFlow.Domain.Customers
{
    internal sealed class DomainCustomerFixture
    {
        public ServiceFlow.Domain.Equipment.DomainEquipmentFixture? Equipment { get; set; }
    }

    internal sealed class IlBodyFixture
    {
        public object Create()
        {
            return new ServiceFlow.Domain.Equipment.DomainEquipmentFixture();
        }
    }

    internal static class GenericProcessor
    {
        public static void Process<T>()
        {
        }
    }

    internal sealed class IlGenericMethodFixture
    {
        public void Call()
        {
            GenericProcessor.Process<ServiceFlow.Domain.Equipment.DomainEquipmentFixture>();
        }
    }

    internal sealed class GenericConstraintFixture<T>
        where T : ServiceFlow.Domain.Equipment.DomainEquipmentFixture
    {
    }

    internal static class GenericMethodConstraintFixture
    {
        public static void Process<T>()
            where T : ServiceFlow.Domain.Equipment.DomainEquipmentFixture
        {
        }
    }
}

namespace ServiceFlow.Domain.Equipment
{
    internal class DomainEquipmentFixture
    {
    }
}

namespace ServiceFlow.Application.Customers
{
    internal sealed class ApplicationHttpFixture
    {
        public System.Net.Http.HttpClient? Client { get; set; }
    }

    internal sealed class ApplicationInfrastructureFixture
    {
        public ServiceFlow.Infrastructure.Persistence.InfrastructureFixture? Infrastructure { get; set; }
    }

    internal sealed class ApplicationAllowedContractFixture
    {
        public ServiceFlow.Application.Equipment.Contracts.IEquipmentContractFixture? Contract { get; set; }
    }
}

namespace ServiceFlow.Infrastructure.Persistence
{
    internal sealed class InfrastructureFixture
    {
    }
}

namespace ServiceFlow.Application.Equipment.Contracts
{
    internal interface IEquipmentContractFixture
    {
    }

    internal interface IEquipmentCycleFixture
    {
        ServiceFlow.Application.Customers.Contracts.ICustomerCycleFixture? Customer { get; }
    }
}

namespace ServiceFlow.Application.Customers.Contracts
{
    internal interface ICustomerCycleFixture
    {
        ServiceFlow.Application.Equipment.Contracts.IEquipmentCycleFixture? Equipment { get; }
    }
}

namespace ServiceFlow.Domain.Costumers
{
    internal sealed class UnknownDomainFixture
    {
    }
}

namespace ServiceFlow.Domain.SharedKernel
{
    internal sealed class SharedKernelMarker
    {
    }

    internal sealed class SharedKernelAllowedFixture
    {
        public SharedKernelMarker? Marker { get; set; }
    }

    internal sealed class SharedKernelForbiddenFixture
    {
        public ServiceFlow.Domain.Equipment.DomainEquipmentFixture? Equipment { get; set; }
    }
}

namespace ServiceFlow.Application.Abstractions
{
    internal interface IAbstractionsMarker
    {
    }

    internal sealed class AbstractionsAllowedFixture
    {
        public ServiceFlow.Domain.SharedKernel.SharedKernelMarker? Marker { get; set; }
    }

    internal sealed class AbstractionsForbiddenFixture
    {
        public ServiceFlow.Application.Equipment.Contracts.IEquipmentContractFixture? Contract { get; set; }
    }
}

namespace ServiceFlow.Application.Common
{
    internal sealed class CommonAllowedFixture
    {
        public ServiceFlow.Application.Abstractions.IAbstractionsMarker? Marker { get; set; }
    }

    internal sealed class CommonForbiddenFixture
    {
        public ServiceFlow.Application.Customers.Contracts.ICustomerCycleFixture? Customer { get; set; }
    }
}

namespace ServiceFlow.Domain.SharedKernel
{
    internal sealed class SharedKernelExternalFixture
    {
        public Mono.Cecil.ModuleDefinition? Module { get; set; }
    }

    internal sealed class SharedKernelBclFixture
    {
        public System.Guid Id { get; set; }
        public System.DateTime Timestamp { get; set; }
    }

    internal sealed class SharedKernelIlExternalFixture
    {
        public System.Type Get() => typeof(Mono.Cecil.ModuleDefinition);
    }
}

namespace ServiceFlow.Application.Abstractions
{
    internal sealed class AbstractionsExternalFixture
    {
        public Mono.Cecil.ModuleDefinition? Module { get; set; }
    }

    internal sealed class AbstractionsBclFixture
    {
        public System.Guid Id { get; set; }
    }
}

namespace ServiceFlow.Application.Common
{
    internal sealed class CommonExternalFixture
    {
        public Mono.Cecil.ModuleDefinition? Module { get; set; }
    }

    internal sealed class CommonBclFixture
    {
        public System.DateTime Timestamp { get; set; }
    }
}

namespace ServiceFlow.Domain.Customers
{
    internal sealed class FakeSharedKernelConsumer
    {
        public ServiceFlow.Domain.SharedKernel.SharedKernelMarker? Marker { get; set; }
    }
}

namespace Helpers
{
    internal sealed class SourceOutsideNamespaceFixture
    {
    }
}

namespace ServiceFlow.Api.Customers
{
    internal sealed class ApiUsingDomainPropertyFixture
    {
        public ServiceFlow.Domain.Equipment.DomainEquipmentFixture? Equipment { get; set; }
    }

    internal sealed class ApiUsingDomainInBodyFixture
    {
        public object Create()
        {
            return new ServiceFlow.Domain.Equipment.DomainEquipmentFixture();
        }
    }

    internal sealed class ApiAllowedApplicationContractFixture
    {
        public ServiceFlow.Application.Equipment.Contracts.IEquipmentContractFixture? Contract { get; set; }
    }
}

namespace Helpers
{
    internal sealed class ApiDomainBypassPropertyFixture
    {
        public ServiceFlow.Domain.Equipment.DomainEquipmentFixture? Entity { get; set; }
    }

    internal sealed class ApiDomainBypassBodyFixture
    {
        public object Create()
        {
            return new ServiceFlow.Domain.Equipment.DomainEquipmentFixture();
        }
    }
}
