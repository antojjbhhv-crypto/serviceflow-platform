using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Application.Abstractions.Persistence;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class PersistenceRegistrationTests
{
    [Fact]
    public void Registers_context_and_transaction_services_when_connection_string_is_configured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ServiceFlow"] =
                    "Host=127.0.0.1;Port=5433;Database=serviceflow;Username=serviceflow;Password=__LOCAL_DB_PASSWORD__"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddServiceFlowPersistence(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();

        Assert.True(context.Database.IsNpgsql());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TransactionHelper>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ITransactionRunner>());
    }

    [Fact]
    public void Registers_context_from_serviceflow_connection_fallback()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SERVICEFLOW_CONNECTION"] =
                    "Host=127.0.0.1;Port=5433;Database=serviceflow;Username=serviceflow;Password=__LOCAL_DB_PASSWORD__"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddServiceFlowPersistence(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetService<ServiceFlowDbContext>());
    }

    [Fact]
    public void Throws_when_connection_string_is_missing()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddServiceFlowPersistence(configuration));

        Assert.Contains("PostgreSQL connection string is required", exception.Message, StringComparison.Ordinal);
    }
}
