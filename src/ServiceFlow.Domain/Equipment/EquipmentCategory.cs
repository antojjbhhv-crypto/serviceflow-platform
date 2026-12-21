using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Equipment;

public sealed class EquipmentCategory : AggregateRoot
{
    private EquipmentCategory()
        : base(Guid.NewGuid())
    {
    }

    private EquipmentCategory(Guid id, Guid? parentId, string code, string name)
        : base(id)
    {
        ParentId = parentId;
        Code = code;
        Name = name;
        IsActive = true;
    }

    public Guid? ParentId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    public static EquipmentCategory Create(Guid? parentId, string code, string name)
    {
        if (parentId == Guid.Empty)
        {
            throw new ArgumentException("Parent category id must not be empty.", nameof(parentId));
        }

        var normalizedCode = NormalizeRequired(code, nameof(code));
        var normalizedName = NormalizeRequired(name, nameof(name));

        return new EquipmentCategory(Guid.NewGuid(), parentId, normalizedCode, normalizedName);
    }

    public void Rename(string code, string name)
    {
        Code = NormalizeRequired(code, nameof(code));
        Name = NormalizeRequired(name, nameof(name));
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
