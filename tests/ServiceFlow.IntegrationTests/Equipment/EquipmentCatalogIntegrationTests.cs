using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Infrastructure.Persistence.Repositories.Equipment;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Equipment;

public sealed class EquipmentCatalogIntegrationTests
{
    [PostgresFact]
    public async Task Migration_creates_catalog_schema_and_rolls_back()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();

        await context.Database.MigrateAsync();

        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync();

        Assert.Equal("boolean", await ScalarAsync(connection,
            "SELECT data_type FROM information_schema.columns " +
            "WHERE table_schema = 'public' AND table_name = 'equipment_categories' " +
            "AND column_name = 'is_active'"));
        Assert.Equal("NO", await ScalarAsync(connection,
            "SELECT is_nullable FROM information_schema.columns " +
            "WHERE table_schema = 'public' AND table_name = 'equipment_categories' " +
            "AND column_name = 'is_active'"));
        Assert.Contains("true", await ScalarAsync(connection,
            "SELECT column_default FROM information_schema.columns " +
            "WHERE table_schema = 'public' AND table_name = 'equipment_categories' " +
            "AND column_name = 'is_active'") ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);

        Assert.Equal("boolean", await ScalarAsync(connection,
            "SELECT data_type FROM information_schema.columns " +
            "WHERE table_schema = 'public' AND table_name = 'equipment_models' " +
            "AND column_name = 'is_active'"));

        Assert.Equal("RESTRICT", await ScalarAsync(connection,
            "SELECT rc.delete_rule " +
            "FROM information_schema.referential_constraints rc " +
            "JOIN information_schema.table_constraints tc " +
            "ON tc.constraint_name = rc.constraint_name AND tc.constraint_schema = rc.constraint_schema " +
            "WHERE tc.table_name = 'equipment_models' AND tc.constraint_type = 'FOREIGN KEY'"));

        Assert.Contains("UNIQUE", await ScalarAsync(connection,
            "SELECT indexdef FROM pg_indexes " +
            "WHERE schemaname = 'public' AND tablename = 'equipment_models' " +
            "AND indexname = 'IX_equipment_models_manufacturer_model_name'"),
            StringComparison.OrdinalIgnoreCase);

        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("0");

        Assert.Null(await ScalarAsync(connection,
            "SELECT to_regclass('public.equipment_categories')::text"));
        Assert.Null(await ScalarAsync(connection,
            "SELECT to_regclass('public.equipment_models')::text"));
    }

    [PostgresFact]
    public async Task Catalog_service_enforces_activation_chain_and_deactivation_order()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var service = CreateService(context);
        var root = await service.CreateCategoryAsync(new(null, "ROOT", "Root"));
        var child = await service.CreateCategoryAsync(new(root.Id, "CHILD", "Child"));
        var model = await service.CreateModelAsync(new(child.Id, "Manufacturer", "Model", null));

        await Assert.ThrowsAsync<EquipmentException>(() => service.DeactivateCategoryAsync(root.Id));
        await service.DeactivateModelAsync(model.Id);
        await Assert.ThrowsAsync<EquipmentException>(() => service.DeactivateCategoryAsync(root.Id));
        await service.DeactivateCategoryAsync(child.Id);
        await service.DeactivateCategoryAsync(root.Id);

        Assert.False((await service.GetCategoryAsync(root.Id)).IsActive);

        await Assert.ThrowsAsync<EquipmentException>(() => service.ReactivateCategoryAsync(child.Id));
        await service.ReactivateCategoryAsync(root.Id);
        await service.ReactivateCategoryAsync(child.Id);
        await service.ReactivateModelAsync(model.Id);

        Assert.True((await service.GetCategoryAsync(child.Id)).IsActive);
        Assert.True((await service.GetModelAsync(model.Id)).IsActive);

        await service.DeactivateModelAsync(model.Id);
        await service.DeactivateCategoryAsync(child.Id);
        await Assert.ThrowsAsync<EquipmentException>(() =>
            service.CreateModelAsync(new(child.Id, "Other", "Model", null)));
    }

    [PostgresFact]
    public async Task Reactivation_rejects_inactive_category_chain()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        var service = CreateService(context);
        var root = await service.CreateCategoryAsync(new(null, "ROOT", "Root"));
        var child = await service.CreateCategoryAsync(new(root.Id, "CHILD", "Child"));
        var model = await service.CreateModelAsync(new(child.Id, "Manufacturer", "Model", null));

        await service.DeactivateModelAsync(model.Id);
        await service.DeactivateCategoryAsync(child.Id);

        await Assert.ThrowsAsync<EquipmentException>(() => service.ReactivateModelAsync(model.Id));
    }

    private static EquipmentCatalogService CreateService(ServiceFlowDbContext context) =>
        new(
            new EquipmentCategoryRepository(context),
            new EquipmentModelRepository(context),
            new EfTransactionRunner(context));

    private static async Task<string?> ScalarAsync(DbConnection connection, string commandText)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = commandText;

        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : (string)value;
    }
}
