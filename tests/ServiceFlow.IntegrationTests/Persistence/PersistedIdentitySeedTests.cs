using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ServiceFlow.Api.Authentication;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class PersistedIdentitySeedTests
{
    [PostgresFact]
    public async Task Seed_is_idempotent_and_persists_user_role_branch_and_primary_access()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using (var migrationContext = database.CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        var configuration = CreateSeedConfiguration();
        await using var provider = CreateIdentityServices(database.ConnectionString);

        await IdentitySeeder.SeedAsync(provider, configuration);
        await IdentitySeeder.SeedAsync(provider, configuration);

        Guid userId;
        Guid branchId;

        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();

            var user = await userManager.FindByNameAsync("seed-admin");
            Assert.NotNull(user);
            Assert.Equal("ACTIVE", user.Status);
            Assert.NotEqual(Guid.Empty, user.Id);
            userId = user.Id;

            var roles = await userManager.GetRolesAsync(user);
            Assert.Contains("Administrator", roles);

            var branch = await context.Branches.SingleAsync(item => item.Code == "TEST-BRANCH");
            branchId = branch.Id;
            Assert.Equal(user.BranchId, branch.Id);

            var access = await context.UserBranchAccess.SingleAsync(
                item => item.UserId == user.Id && item.BranchId == branch.Id);
            Assert.Null(access.AccessScope);

            // Two persisted users: the seeded administrator plus the dedicated system actor
            // inserted by migration S72SystemActor (no branch, no password, no roles).
            Assert.Equal(2, await context.Users.CountAsync());
            Assert.True(await context.Users.AnyAsync(item =>
                item.Id == ServiceFlow.Domain.Operations.SystemActor.UserId &&
                item.PasswordHash == null &&
                item.BranchId == null));
            Assert.Equal(6, await context.Roles.CountAsync());
            Assert.Equal(1, await context.Branches.CountAsync());
            Assert.Equal(1, await context.UserBranchAccess.CountAsync());
            Assert.Equal(1, await context.UserRoles.CountAsync());
        }

        await using (var restartedProvider = CreateIdentityServices(database.ConnectionString))
        {
            using var scope = restartedProvider.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
            var persisted = await userManager.FindByIdAsync(userId.ToString());
            Assert.NotNull(persisted);
            Assert.Equal(branchId, persisted.BranchId);
            Assert.Equal("ACTIVE", persisted.Status);
            Assert.Contains("Administrator", await userManager.GetRolesAsync(persisted));
        }
    }

    [PostgresFact]
    public async Task Seeder_assigns_primary_branch_to_existing_user_with_null_branch_atomically()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using (var migrationContext = database.CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        var configuration = CreateSeedConfiguration();
        await using var provider = CreateIdentityServices(database.ConnectionString);

        using (var scope = provider.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
            var result = await userManager.CreateAsync(new ServiceFlowUser
            {
                UserName = "seed-admin",
                Email = "seed-admin@example.test",
                DisplayName = "Seed Administrator",
                Status = "ACTIVE",
                BranchId = null
            }, "Seed-Only-Password-2026!");

            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        await IdentitySeeder.SeedAsync(provider, configuration);

        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
            var user = await context.Users.SingleAsync(item => item.UserName == "seed-admin");
            var branch = await context.Branches.SingleAsync(item => item.Code == "TEST-BRANCH");
            Assert.Equal(branch.Id, user.BranchId);

            var access = await context.UserBranchAccess.SingleAsync(
                item => item.UserId == user.Id && item.BranchId == branch.Id);
            Assert.Null(access.AccessScope);
        }
    }


    [PostgresFact]
    public async Task Seeder_repairs_a_missing_primary_access_row_only_under_a_user_lock()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using (var migrationContext = database.CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        var configuration = CreateSeedConfiguration();
        await using var provider = CreateIdentityServices(database.ConnectionString);
        await IdentitySeeder.SeedAsync(provider, configuration);

        Guid userId;
        Guid branchId;
        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
            var user = await context.Users.SingleAsync(item => item.UserName == "seed-admin");
            var branch = await context.Branches.SingleAsync(item => item.Code == "TEST-BRANCH");
            userId = user.Id;
            branchId = branch.Id;

            // Test-fixture corruption simulates a legacy/inconsistent database state.
            await context.UserBranchAccess
                .Where(item => item.UserId == userId && item.BranchId == branchId)
                .ExecuteDeleteAsync();
        }

        await IdentitySeeder.SeedAsync(provider, configuration);

        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
            var user = await context.Users.SingleAsync(item => item.Id == userId);
            Assert.Equal(branchId, user.BranchId);

            var access = await context.UserBranchAccess.SingleAsync(
                item => item.UserId == userId && item.BranchId == branchId);
            Assert.Null(access.AccessScope);
        }
    }

    [PostgresFact]
    public async Task Sign_in_manager_allows_only_active_users()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using (var migrationContext = database.CreateContext())
        {
            await migrationContext.Database.MigrateAsync();
        }

        var configuration = CreateSeedConfiguration();
        await using var provider = CreateIdentityServices(database.ConnectionString);
        await IdentitySeeder.SeedAsync(provider, configuration);

        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
        var signInManager = scope.ServiceProvider.GetRequiredService<SignInManager<ServiceFlowUser>>();
        var user = await userManager.FindByNameAsync("seed-admin");

        Assert.NotNull(user);
        Assert.True(await signInManager.CanSignInAsync(user));

        user.Status = "INACTIVE";
        var update = await userManager.UpdateAsync(user);
        Assert.True(update.Succeeded, string.Join("; ", update.Errors.Select(error => error.Description)));

        Assert.False(await signInManager.CanSignInAsync(user));
    }

    private static IConfiguration CreateSeedConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:SeedUserName"] = "seed-admin",
                ["Authentication:SeedPassword"] = "Seed-Only-Password-2026!",
                ["Authentication:SeedDisplayName"] = "Seed Administrator",
                ["Authentication:SeedEmail"] = "seed-admin@example.test",
                ["Branches:SeedCode"] = "TEST-BRANCH",
                ["Branches:SeedName"] = "Test Branch",
                ["Branches:SeedDisplayTimezone"] = "UTC"
            })
            .Build();

    private static ServiceProvider CreateIdentityServices(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();

        services.AddDbContext<ServiceFlowDbContext>((serviceProvider, options) =>
        {
            options
                .UseNpgsql(connectionString)
                .UseApplicationServiceProvider(serviceProvider);
        });

        services.AddIdentityCore<ServiceFlowUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
            })
            .AddRoles<ServiceFlowRole>()
            .AddEntityFrameworkStores<ServiceFlowDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme);
        services.AddScoped<SignInManager<ServiceFlowUser>, ServiceFlowSignInManager>();

        return services.BuildServiceProvider(validateScopes: true);
    }
}
