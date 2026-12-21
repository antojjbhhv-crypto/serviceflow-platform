using ServiceFlow.Application.Abstractions.Persistence;
using ServiceFlow.Application.Equipment.Contracts;
using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Application.Equipment;

public sealed class EquipmentCatalogService
{
    private readonly IEquipmentCategoryRepository _categories;
    private readonly IEquipmentModelRepository _models;
    private readonly ITransactionRunner _transactions;

    public EquipmentCatalogService(
        IEquipmentCategoryRepository categories,
        IEquipmentModelRepository models,
        ITransactionRunner transactions)
    {
        _categories = categories;
        _models = models;
        _transactions = transactions;
    }

    public async Task<IReadOnlyList<EquipmentCategoryDto>> GetCategoriesAsync(
        bool includeInactive,
        CancellationToken cancellationToken = default)
    {
        var categories = await _categories.GetAllAsync(includeInactive, cancellationToken);
        return categories.Select(Map).ToList();
    }

    public async Task<EquipmentCategoryDto> GetCategoryAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var category = await _categories.GetByIdAsync(id, cancellationToken)
            ?? throw EquipmentException.NotFound("Equipment category was not found.");

        return Map(category);
    }

    public Task<EquipmentCategoryDto> CreateCategoryAsync(
        CreateEquipmentCategoryRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(token => CreateCategoryCoreAsync(request, token), cancellationToken);

    public Task<EquipmentCategoryDto> CreateCategoryForIdempotentCommandAsync(
        CreateEquipmentCategoryRequest request,
        CancellationToken cancellationToken = default) =>
        CreateCategoryCoreAsync(request, cancellationToken);

    private async Task<EquipmentCategoryDto> CreateCategoryCoreAsync(
        CreateEquipmentCategoryRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ParentId is { } parentId)
        {
            var parent = await _categories.GetByIdForUpdateAsync(parentId, cancellationToken)
                ?? throw EquipmentException.NotFound("Parent equipment category was not found.");

            if (!parent.IsActive)
            {
                throw EquipmentException.Precondition("Parent equipment category is inactive.");
            }
        }

        var category = EquipmentCategory.Create(request.ParentId, request.Code, request.Name);
        await _categories.AddAsync(category, cancellationToken);
        return Map(category);
    }

    public Task<EquipmentCategoryDto> UpdateCategoryAsync(
        Guid id,
        UpdateEquipmentCategoryRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            var category = await _categories.GetByIdForUpdateAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment category was not found.");

            category.Rename(request.Code, request.Name);
            return Map(category);
        }, cancellationToken);

    public Task<EquipmentCategoryDto> DeactivateCategoryAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            var existing = await _categories.GetByIdAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment category was not found.");

            if (existing.ParentId is { } parentId)
            {
                await _categories.GetByIdForUpdateAsync(parentId, token);
            }

            var subtree = await _categories.LockSubtreeAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment category was not found.");

            var category = subtree.Categories.Single(item => item.Id == id);

            if (!category.IsActive)
            {
                return Map(category);
            }

            if (subtree.Categories.Any(item => item.Id != id && item.IsActive))
            {
                throw EquipmentException.Precondition(
                    "Equipment category has active descendant categories.");
            }

            if (subtree.Models.Any(model => model.IsActive))
            {
                throw EquipmentException.Precondition(
                    "Equipment category has active models in its subtree.");
            }

            category.Deactivate();
            return Map(category);
        }, cancellationToken);

    public Task<EquipmentCategoryDto> ReactivateCategoryAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            var existing = await _categories.GetByIdAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment category was not found.");

            if (existing.ParentId is { } parentId)
            {
                var parent = await _categories.GetByIdForUpdateAsync(parentId, token)
                    ?? throw EquipmentException.NotFound("Parent equipment category was not found.");

                if (!parent.IsActive)
                {
                    throw EquipmentException.Precondition("Parent equipment category is inactive.");
                }
            }

            var category = await _categories.GetByIdForUpdateAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment category was not found.");

            if (!category.IsActive)
            {
                category.Reactivate();
            }

            return Map(category);
        }, cancellationToken);

    public async Task<IReadOnlyList<EquipmentModelDto>> GetModelsAsync(
        Guid? categoryId,
        bool includeInactive,
        CancellationToken cancellationToken = default)
    {
        var models = await _models.GetAllAsync(categoryId, includeInactive, cancellationToken);
        return models.Select(Map).ToList();
    }

    public async Task<EquipmentModelDto> GetModelAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var model = await _models.GetByIdAsync(id, cancellationToken)
            ?? throw EquipmentException.NotFound("Equipment model was not found.");

        return Map(model);
    }

    public Task<EquipmentModelDto> CreateModelAsync(
        CreateEquipmentModelRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(token => CreateModelCoreAsync(request, token), cancellationToken);

    public Task<EquipmentModelDto> CreateModelForIdempotentCommandAsync(
        CreateEquipmentModelRequest request,
        CancellationToken cancellationToken = default) =>
        CreateModelCoreAsync(request, cancellationToken);

    private async Task<EquipmentModelDto> CreateModelCoreAsync(
        CreateEquipmentModelRequest request,
        CancellationToken cancellationToken)
    {
        var category = await _categories.GetByIdForUpdateAsync(request.CategoryId, cancellationToken)
            ?? throw EquipmentException.NotFound("Equipment category was not found.");

        if (!category.IsActive)
        {
            throw EquipmentException.Precondition("Equipment category is inactive.");
        }

        var model = EquipmentModel.Create(
            request.CategoryId,
            request.Manufacturer,
            request.ModelName,
            request.Specifications);

        await _models.AddAsync(model, cancellationToken);
        return Map(model);
    }

    public Task<EquipmentModelDto> UpdateModelAsync(
        Guid id,
        UpdateEquipmentModelRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            if (request.CategoryId is { } targetCategoryId)
            {
                var targetCategory = await _categories.GetByIdForUpdateAsync(targetCategoryId, token)
                    ?? throw EquipmentException.NotFound("Equipment category was not found.");

                if (!targetCategory.IsActive)
                {
                    throw EquipmentException.Precondition("Equipment category is inactive.");
                }
            }

            var model = await _models.GetByIdForUpdateAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment model was not found.");

            if (request.CategoryId is { } requestedCategoryId &&
                model.CategoryId != requestedCategoryId)
            {
                model.ChangeCategory(requestedCategoryId);
            }

            model.UpdateDetails(request.Manufacturer, request.ModelName, request.Specifications);
            return Map(model);
        }, cancellationToken);

    public Task<EquipmentModelDto> DeactivateModelAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            var model = await _models.GetByIdForUpdateAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment model was not found.");

            if (model.IsActive)
            {
                model.Deactivate();
            }

            return Map(model);
        }, cancellationToken);

    public Task<EquipmentModelDto> ReactivateModelAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            var existing = await _models.GetByIdAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment model was not found.");

            await _categories.GetByIdForUpdateAsync(existing.CategoryId, token);

            var model = await _models.GetByIdForUpdateAsync(id, token)
                ?? throw EquipmentException.NotFound("Equipment model was not found.");

            var ancestors = await _categories.GetAncestorChainAsync(model.CategoryId, token);

            if (ancestors.Count == 0 || ancestors.Any(category => !category.IsActive))
            {
                throw EquipmentException.Precondition(
                    "Equipment model category or one of its ancestors is inactive.");
            }

            if (!model.IsActive)
            {
                model.Reactivate();
            }

            return Map(model);
        }, cancellationToken);

    private async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _transactions.ExecuteAsync(operation, cancellationToken);
        }
        catch (ArgumentException exception)
        {
            throw EquipmentException.Validation(exception.Message);
        }
    }

    private static EquipmentCategoryDto Map(EquipmentCategory category) =>
        new(category.Id, category.ParentId, category.Code, category.Name, category.IsActive);

    private static EquipmentModelDto Map(EquipmentModel model) =>
        new(
            model.Id,
            model.CategoryId,
            model.Manufacturer,
            model.ModelName,
            model.Specifications,
            model.IsActive);
}
