using Microsoft.EntityFrameworkCore;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class AssetStatusModelTests
{
    [Fact]
    public void EF_model_uses_G15_uppercase_asset_statuses()
    {
        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql("Host=localhost;Database=serviceflow_model_only;Username=unused;Password=unused")
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        using var context = new ServiceFlowDbContext(options);
        var asset = context.Model.FindEntityType(typeof(Asset));
        Assert.NotNull(asset);

        var converter = asset!.FindProperty(nameof(Asset.Status))!.GetValueConverter();
        Assert.NotNull(converter);
        Assert.Equal(typeof(AssetStatus), converter!.ModelClrType);
        Assert.Equal("ACTIVE", converter.ConvertToProvider(AssetStatus.Active));
        Assert.Equal("OUT_OF_SERVICE", converter.ConvertToProvider(AssetStatus.OutOfService));
        Assert.Equal("RETIRED", converter.ConvertToProvider(AssetStatus.Retired));
        Assert.Equal(AssetStatus.Active, converter.ConvertFromProvider("ACTIVE"));
        Assert.Equal(AssetStatus.OutOfService, converter.ConvertFromProvider("OUT_OF_SERVICE"));
        Assert.Equal(AssetStatus.Retired, converter.ConvertFromProvider("RETIRED"));
        Assert.Throws<InvalidOperationException>(() => converter.ConvertFromProvider("Active"));
        Assert.Throws<InvalidOperationException>(() => converter.ConvertFromProvider("out_of_service"));
    }
}
