using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Infrastructure.Persistence.Repositories.Equipment;

public sealed class EquipmentCategoryRepository : IEquipmentCategoryRepository
{
    private readonly ServiceFlowDbContext _dbContext;

    public EquipmentCategoryRepository(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<EquipmentCategory?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.EquipmentCategories
            .AsNoTracking()
            .SingleOrDefaultAsync(category => category.Id == id, cancellationToken);

    public async Task<EquipmentCategory?> GetByIdForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var categories = await _dbContext.EquipmentCategories
            .FromSqlInterpolated($"SELECT * FROM equipment_categories WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return categories.SingleOrDefault();
    }

    public async Task<IReadOnlyList<EquipmentCategory>> GetAllAsync(
        bool includeInactive,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.EquipmentCategories.AsNoTracking();

        if (!includeInactive)
        {
            query = query.Where(category => category.IsActive);
        }

        return await query
            .OrderBy(category => category.Code)
            .ThenBy(category => category.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(EquipmentCategory category, CancellationToken cancellationToken)
    {
        await _dbContext.EquipmentCategories.AddAsync(category, cancellationToken);
    }

    public async Task<CategorySubtreeSnapshot?> LockSubtreeAsync(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var exists = await _dbContext.EquipmentCategories
            .AsNoTracking()
            .AnyAsync(category => category.Id == categoryId, cancellationToken);

        if (!exists)
        {
            return null;
        }

        var lockedCategories = new Dictionary<Guid, EquipmentCategory>();
        var lockedModels = new Dictionary<Guid, EquipmentModel>();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var categoryIds = await GetSubtreeCategoryIdsAsync(categoryId, cancellationToken);

            foreach (var id in categoryIds.Where(id => !lockedCategories.ContainsKey(id)))
            {
                var category = await LockCategoryAsync(id, cancellationToken);
                if (category is not null)
                {
                    lockedCategories[id] = category;
                }
            }

            var knownCategoryIds = lockedCategories.Keys.ToArray();
            var modelIds = await _dbContext.EquipmentModels
                .AsNoTracking()
                .Where(model => knownCategoryIds.Contains(model.CategoryId))
                .Select(model => model.Id)
                .ToListAsync(cancellationToken);

            foreach (var id in modelIds.Where(id => !lockedModels.ContainsKey(id)))
            {
                var model = await LockModelAsync(id, cancellationToken);
                if (model is not null)
                {
                    lockedModels[id] = model;
                }
            }

            var currentCategoryIds = await GetSubtreeCategoryIdsAsync(categoryId, cancellationToken);
            var currentModelIds = await _dbContext.EquipmentModels
                .AsNoTracking()
                .Where(model => currentCategoryIds.Contains(model.CategoryId))
                .Select(model => model.Id)
                .ToListAsync(cancellationToken);

            if (currentCategoryIds.All(lockedCategories.ContainsKey) &&
                currentModelIds.All(lockedModels.ContainsKey))
            {
                return new CategorySubtreeSnapshot(
                    lockedCategories.Values.ToList(),
                    lockedModels.Values.ToList());
            }
        }

        throw new InvalidOperationException(
            "Equipment category subtree did not stabilize while acquiring locks.");
    }

    public async Task<IReadOnlyList<EquipmentCategory>> GetAncestorChainAsync(
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var chain = new List<EquipmentCategory>();
        var visited = new HashSet<Guid>();
        var current = await GetByIdAsync(categoryId, cancellationToken);

        while (current is not null && visited.Add(current.Id))
        {
            chain.Add(current);

            if (current.ParentId is not { } parentId)
            {
                break;
            }

            current = await GetByIdAsync(parentId, cancellationToken);
        }

        return chain;
    }

    private async Task<EquipmentCategory?> LockCategoryAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var categories = await _dbContext.EquipmentCategories
            .FromSqlInterpolated($"SELECT * FROM equipment_categories WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return categories.SingleOrDefault();
    }

    private async Task<EquipmentModel?> LockModelAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var models = await _dbContext.EquipmentModels
            .FromSqlInterpolated($"SELECT * FROM equipment_models WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return models.SingleOrDefault();
    }

    private async Task<IReadOnlyList<Guid>> GetSubtreeCategoryIdsAsync(
        Guid rootId,
        CancellationToken cancellationToken)
    {
        var connection = _dbContext.Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            WITH RECURSIVE subtree AS (
                SELECT id, 0 AS depth
                FROM equipment_categories
                WHERE id = @root_id
                UNION ALL
                SELECT category.id, subtree.depth + 1
                FROM equipment_categories AS category
                INNER JOIN subtree ON category.parent_id = subtree.id
            )
            SELECT id
            FROM subtree
            ORDER BY depth, id;
            """;

        var parameter = command.CreateParameter();
        parameter.ParameterName = "root_id";
        parameter.Value = rootId;
        command.Parameters.Add(parameter);

        var ids = new List<Guid>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
