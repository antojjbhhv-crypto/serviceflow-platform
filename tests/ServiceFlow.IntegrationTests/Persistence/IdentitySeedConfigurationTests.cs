using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Api.Authentication;
using Xunit;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class IdentitySeedConfigurationTests
{
    [Fact]
    public async Task Seed_is_noop_when_seed_user_name_and_password_are_absent()
    {
        var configuration = new ConfigurationBuilder().Build();
        await using var provider = new ServiceCollection().BuildServiceProvider();

        await IdentitySeeder.SeedAsync(provider, configuration);
    }

    [Fact]
    public async Task Seed_throws_when_only_one_of_user_name_or_password_is_configured()
    {
        var cases = new (string? UserName, string? Password)[]
        {
            ("seed-admin", null),
            (null, "ServiceFlow!2026")
        };

        foreach (var (userName, password) in cases)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:SeedUserName"] = userName,
                    ["Authentication:SeedPassword"] = password
                })
                .Build();
            await using var provider = new ServiceCollection().BuildServiceProvider();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => IdentitySeeder.SeedAsync(provider, configuration));

            Assert.Contains("must be configured together", exception.Message, StringComparison.Ordinal);
        }
    }
}
