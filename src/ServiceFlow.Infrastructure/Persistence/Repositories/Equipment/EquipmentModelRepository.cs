using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Infrastructure.Persistence.Repositories.Equipment;

public sealed class EquipmentModelRepository : IEquipmentModelRepository
{
    private readonly ServiceFlowDbContext _dbContext;

    public EquipmentModelRepository(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<EquipmentModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.EquipmentModels
            .AsNoTracking()
            .SingleOrDefaultAsync(model => model.Id == id, cancellationToken);

    public async Task<EquipmentModel?> GetByIdForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var models = await _dbContext.EquipmentModels
            .FromSqlInterpolated($"SELECT * FROM equipment_models WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken);

        return models.SingleOrDefault();
    }

    public async Task<IReadOnlyList<EquipmentModel>> GetAllAsync(
        Guid? categoryId,
        bool includeInactive,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.EquipmentModels.AsNoTracking();

        if (categoryId is { } id)
        {
            query = query.Where(model => model.CategoryId == id);
        }

        if (!includeInactive)
        {
            query = query.Where(model => model.IsActive);
        }

        return await query
            .OrderBy(model => model.Manufacturer)
            .ThenBy(model => model.ModelName)
            .ThenBy(model => model.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(EquipmentModel model, CancellationToken cancellationToken)
    {
        await _dbContext.EquipmentModels.AddAsync(model, cancellationToken);
    }
}
