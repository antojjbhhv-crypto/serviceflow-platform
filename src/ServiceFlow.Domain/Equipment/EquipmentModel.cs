using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Equipment;

public sealed class EquipmentModel : AggregateRoot
{
    private EquipmentModel()
        : base(Guid.NewGuid())
    {
    }

    private EquipmentModel(
        Guid id,
        Guid categoryId,
        string manufacturer,
        string modelName,
        string? specifications)
        : base(id)
    {
        CategoryId = categoryId;
        Manufacturer = manufacturer;
        ModelName = modelName;
        Specifications = specifications;
        IsActive = true;
    }

    public Guid CategoryId { get; private set; }

    public string Manufacturer { get; private set; } = string.Empty;

    public string ModelName { get; private set; } = string.Empty;

    public string? Specifications { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static EquipmentModel Create(
        Guid categoryId,
        string manufacturer,
        string modelName,
        string? specifications)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category id must not be empty.", nameof(categoryId));
        }

        return new EquipmentModel(
            Guid.NewGuid(),
            categoryId,
            NormalizeRequired(manufacturer, nameof(manufacturer)),
            NormalizeRequired(modelName, nameof(modelName)),
            specifications);
    }

    public void UpdateDetails(string manufacturer, string modelName, string? specifications)
    {
        Manufacturer = NormalizeRequired(manufacturer, nameof(manufacturer));
        ModelName = NormalizeRequired(modelName, nameof(modelName));
        Specifications = specifications;
    }

    public void ChangeCategory(Guid categoryId)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category id must not be empty.", nameof(categoryId));
        }

        CategoryId = categoryId;
    }

    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;

    private static string NormalizeRequired(string value, string paramName)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Value must not be empty.", paramName);
        }

        return normalized;
    }
}
