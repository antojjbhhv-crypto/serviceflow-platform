using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceFlow.Api.Authentication;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var userName = configuration["Authentication:SeedUserName"];
        var password = configuration["Authentication:SeedPassword"];

        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        using var scope = services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
        var existing = await userManager.FindByNameAsync(userName);

        if (existing is not null)
        {
            return;
        }

        var user = new ServiceFlowUser
        {
            UserName = userName,
            DisplayName = configuration["Authentication:SeedDisplayName"] ?? userName,
            Email = configuration["Authentication:SeedEmail"]
        };

        var createResult = await userManager.CreateAsync(user, password);

        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Unable to seed the configured ServiceFlow user: " +
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
        }

        user.Roles.Add("Administrator");
        var updateResult = await userManager.UpdateAsync(user);

        if (!updateResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Unable to assign the seeded ServiceFlow role: " +
                string.Join("; ", updateResult.Errors.Select(error => error.Description)));
        }
    }
}
