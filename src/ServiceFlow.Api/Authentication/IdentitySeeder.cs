using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Api.Authentication;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var userName = configuration["Authentication:SeedUserName"];
        var password = configuration["Authentication:SeedPassword"];

        if (string.IsNullOrWhiteSpace(userName) && string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Both Authentication:SeedUserName and Authentication:SeedPassword must be configured together.");
        }

        var branchCode = configuration["Branches:SeedCode"];
        var branchName = configuration["Branches:SeedName"];
        var displayTimezone = configuration["Branches:SeedDisplayTimezone"];

        if (string.IsNullOrWhiteSpace(branchCode) ||
            string.IsNullOrWhiteSpace(branchName) ||
            string.IsNullOrWhiteSpace(displayTimezone))
        {
            throw new InvalidOperationException(
                "Branches:SeedCode, Branches:SeedName and Branches:SeedDisplayTimezone are required when the seed user is configured.");
        }

        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ServiceFlowRole>>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var branch = await dbContext.Branches.SingleOrDefaultAsync(item => item.Code == branchCode);
        if (branch is null)
        {
            branch = new Branch
            {
                Id = Guid.NewGuid(),
                Code = branchCode,
                Name = branchName,
                DisplayTimezone = displayTimezone,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow
            };
            dbContext.Branches.Add(branch);
            await dbContext.SaveChangesAsync();
        }
        else if (!branch.IsActive ||
                 !string.Equals(branch.Name, branchName, StringComparison.Ordinal) ||
                 !string.Equals(branch.DisplayTimezone, displayTimezone, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The configured seed branch already exists with different or inactive settings. Refusing to mutate it implicitly.");
        }

        const string administratorRoleName = "Administrator";
        const string administratorRoleCode = "ADMINISTRATOR";

        var administratorRole = await roleManager.FindByNameAsync(administratorRoleName);
        if (administratorRole is null)
        {
            administratorRole = new ServiceFlowRole
            {
                Id = Guid.NewGuid(),
                Code = administratorRoleCode,
                Name = administratorRoleName
            };

            var roleResult = await roleManager.CreateAsync(administratorRole);
            EnsureSucceeded(roleResult, "create the Administrator role");
        }
        else if (!string.Equals(administratorRole.Code, administratorRoleCode, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "The existing Administrator role has an unexpected roles.code. Refusing to overwrite it.");
        }

        var additionalRoles = new[]
        {
            ("Dispatcher", "DISPATCHER"),
            ("Technician", "TECHNICIAN"),
            ("WarehouseManager", "WAREHOUSEMANAGER"),
            ("Manager", "MANAGER"),
            ("Customer", "CUSTOMER")
        };

        foreach (var (roleName, roleCode) in additionalRoles)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                role = new ServiceFlowRole
                {
                    Id = Guid.NewGuid(),
                    Code = roleCode,
                    Name = roleName
                };

                var roleResult = await roleManager.CreateAsync(role);
                EnsureSucceeded(roleResult, $"create the {roleName} role");
            }
            else if (!string.Equals(role.Code, roleCode, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The existing {roleName} role has an unexpected roles.code. Refusing to overwrite it.");
            }
        }

        var user = await userManager.FindByNameAsync(userName);
        if (user is null)
        {
            user = new ServiceFlowUser
            {
                Id = Guid.NewGuid(),
                UserName = userName,
                DisplayName = configuration["Authentication:SeedDisplayName"] ?? userName,
                Email = configuration["Authentication:SeedEmail"],
                BranchId = branch.Id,
                Status = "ACTIVE",
                LockoutEnabled = true,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };

            var createResult = await userManager.CreateAsync(user, password);
            EnsureSucceeded(createResult, "create the configured seed user");

            dbContext.UserBranchAccess.Add(new UserBranchAccess
            {
                UserId = user.Id,
                BranchId = branch.Id,
                AccessScope = null,
                GrantedAt = DateTimeOffset.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }
        else
        {
            // Every write that can repair or assign primary-branch access must serialize
            // against G5's users FOR SHARE check. Refresh the tracked identity after FOR UPDATE.
            var lockedUser = await dbContext.Users
                .FromSqlInterpolated($"SELECT * FROM users WHERE id = {user.Id} FOR UPDATE")
                .AsNoTracking()
                .SingleAsync();
            dbContext.Entry(user).CurrentValues.SetValues(lockedUser);

            if (!string.Equals(user.Status, "ACTIVE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The configured seed user is not ACTIVE. The seeder will not reactivate an existing account.");
            }

            var access = await dbContext.UserBranchAccess
                .SingleOrDefaultAsync(item => item.UserId == user.Id && item.BranchId == branch.Id);

            if (access is not null && access.AccessScope is not null)
            {
                throw new InvalidOperationException(
                    "The seed branch access has a non-null access_scope; refusing to convert it implicitly.");
            }

            if (user.BranchId is null)
            {
                if (access is null)
                {
                    dbContext.UserBranchAccess.Add(new UserBranchAccess
                    {
                        UserId = user.Id,
                        BranchId = branch.Id,
                        AccessScope = null,
                        GrantedAt = DateTimeOffset.UtcNow
                    });
                }

                user.BranchId = branch.Id;
                user.UpdatedAt = DateTimeOffset.UtcNow;
                var updateResult = await userManager.UpdateAsync(user);
                EnsureSucceeded(updateResult, "assign the seed user's first branch");
            }
            else if (user.BranchId != branch.Id)
            {
                throw new InvalidOperationException(
                    "The existing seed user belongs to a different primary branch. Refusing to reassign it implicitly.");
            }
            else if (access is null)
            {
                dbContext.UserBranchAccess.Add(new UserBranchAccess
                {
                    UserId = user.Id,
                    BranchId = branch.Id,
                    AccessScope = null,
                    GrantedAt = DateTimeOffset.UtcNow
                });
                await dbContext.SaveChangesAsync();
            }
        }

        if (!await userManager.IsInRoleAsync(user, administratorRoleName))
        {
            var addRoleResult = await userManager.AddToRoleAsync(user, administratorRoleName);
            EnsureSucceeded(addRoleResult, "assign the Administrator role to the seed user");
        }

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}"));
            throw new InvalidOperationException($"Unable to {operation}: {errors}");
        }
    }
}
