using Microsoft.EntityFrameworkCore;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class CustomerModelTests
{
    [Fact]
    public void EF_model_metadata_matches_S2_1()
    {
        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql("Host=localhost;Database=serviceflow_model_only;Username=unused;Password=unused")
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        using var context = new ServiceFlowDbContext(options);
        var model = context.Model;

        var account = model.FindEntityType(typeof(CustomerUserAccount));
        Assert.NotNull(account);
        var primaryKey = account!.FindPrimaryKey();
        Assert.NotNull(primaryKey);
        Assert.Single(primaryKey!.Properties);
        Assert.Equal(nameof(CustomerUserAccount.UserId), primaryKey.Properties[0].Name);
        Assert.DoesNotContain(
            account.GetIndexes(),
            index => index.Properties.Count == 1
                     && index.Properties[0].Name == nameof(CustomerUserAccount.UserId));

        var contact = model.FindEntityType(typeof(CustomerContact))!;
        var primaryIndex = contact.GetIndexes()
            .Single(index => index.GetDatabaseName() == "ux_customer_contacts_primary");
        Assert.True(primaryIndex.IsUnique);
        Assert.Equal("is_primary = true", primaryIndex.GetFilter());
        Assert.Single(primaryIndex.Properties);
        Assert.Equal(nameof(CustomerContact.CustomerId), primaryIndex.Properties[0].Name);

        var customer = model.FindEntityType(typeof(Customer))!;
        var statusConverter = customer.FindProperty(nameof(Customer.Status))!.GetValueConverter();
        Assert.NotNull(statusConverter);
        Assert.Equal(typeof(CustomerStatus), statusConverter!.ModelClrType);
        Assert.Equal("ACTIVE", statusConverter.ConvertToProvider(CustomerStatus.Active));
        Assert.Equal("INACTIVE", statusConverter.ConvertToProvider(CustomerStatus.Inactive));
        Assert.Equal(CustomerStatus.Active, statusConverter.ConvertFromProvider("ACTIVE"));
        Assert.Equal(CustomerStatus.Inactive, statusConverter.ConvertFromProvider("INACTIVE"));

        var kindConverter = customer.FindProperty(nameof(Customer.Kind))!.GetValueConverter();
        Assert.NotNull(kindConverter);
        Assert.Equal("person", kindConverter!.ConvertToProvider(CustomerKind.Person));
        Assert.Equal("company", kindConverter.ConvertToProvider(CustomerKind.Company));
        Assert.Equal(CustomerKind.Person, kindConverter.ConvertFromProvider("person"));
        Assert.Equal(CustomerKind.Company, kindConverter.ConvertFromProvider("company"));

        Assert.All(
            model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()),
            foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }
}
