using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class PostgreSqlMigrationTests
{
    [PostgresFact]
    public async Task Initial_migration_applies_and_rolls_back_on_disposable_database()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();

        await context.Database.MigrateAsync();

        var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
        Assert.Contains(appliedMigrations, migration => migration.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());

        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("0");

        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
    }
}
