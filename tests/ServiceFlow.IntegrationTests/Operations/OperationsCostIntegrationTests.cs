using Microsoft.EntityFrameworkCore;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence.Repositories.Operations;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class OperationsCostIntegrationTests
{
    [PostgresFact]
    public async Task Concurrent_part_cost_increments_are_atomic()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var setup = database.CreateContext();
        await setup.Database.MigrateAsync();

        var branch = new Branch
        {
            Id = Guid.NewGuid(),
            Code = "COST-B",
            Name = "Cost Branch",
            DisplayTimezone = "UTC",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        setup.Branches.Add(branch);

        var customer = Customer.Create(branch.Id, "Concurrent Customer", "", "", "", "");
        setup.Customers.Add(customer);

        var asset = Asset.Create(customer.Id, null, "Concurrent Asset", "", "", "SN-CONCURRENT", null, null, "", "");
        setup.Assets.Add(asset);

        var request = ServiceRequest.Create(
            "REQ-CONCURRENT-1",
            customer.Id,
            asset.Id,
            customer.BranchId,
            "Concurrent test",
            ServicePriority.Normal,
            Guid.NewGuid());
        setup.ServiceRequests.Add(request);

        var order = WorkOrder.Create("WO-CONCURRENT-1", request.Id);
        setup.WorkOrders.Add(order);
        await setup.SaveChangesAsync();

        await using var firstContext = database.CreateContext();
        await using var secondContext = database.CreateContext();
        var firstRepository = new OperationsRepository(firstContext);
        var secondRepository = new OperationsRepository(secondContext);

        await Task.WhenAll(
            firstRepository.AddWorkOrderPartsCostAsync(order.Id, 100m, CancellationToken.None),
            secondRepository.AddWorkOrderPartsCostAsync(order.Id, 200m, CancellationToken.None));

        var totalCost = await setup.WorkOrders
            .Where(item => item.Id == order.Id)
            .Select(item => item.PartsCost)
            .SingleAsync();

        Assert.Equal(300m, totalCost);
    }
}
