using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Application.Equipment;

public sealed record CategorySubtreeSnapshot(
    IReadOnlyList<EquipmentCategory> Categories,
    IReadOnlyList<EquipmentModel> Models);

public interface IEquipmentCategoryRepository
{
    Task<EquipmentCategory?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<EquipmentCategory?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<EquipmentCategory>> GetAllAsync(
        bool includeInactive,
        CancellationToken cancellationToken);

    Task AddAsync(EquipmentCategory category, CancellationToken cancellationToken);

    Task<CategorySubtreeSnapshot?> LockSubtreeAsync(
        Guid categoryId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<EquipmentCategory>> GetAncestorChainAsync(
        Guid categoryId,
        CancellationToken cancellationToken);
}

public interface IEquipmentModelRepository
{
    Task<EquipmentModel?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<EquipmentModel?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<EquipmentModel>> GetAllAsync(
        Guid? categoryId,
        bool includeInactive,
        CancellationToken cancellationToken);

    Task AddAsync(EquipmentModel model, CancellationToken cancellationToken);
}
