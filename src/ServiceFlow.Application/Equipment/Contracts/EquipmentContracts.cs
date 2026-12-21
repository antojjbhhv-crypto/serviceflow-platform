namespace ServiceFlow.Application.Equipment.Contracts;

public sealed record EquipmentCategoryDto(
    Guid Id,
    Guid? ParentId,
    string Code,
    string Name,
    bool IsActive);

public sealed record EquipmentModelDto(
    Guid Id,
    Guid CategoryId,
    string Manufacturer,
    string ModelName,
    string? Specifications,
    bool IsActive);

public sealed record CreateEquipmentCategoryRequest(
    Guid? ParentId,
    string Code,
    string Name);

public sealed record UpdateEquipmentCategoryRequest(
    string Code,
    string Name);

public sealed record CreateEquipmentModelRequest(
    Guid CategoryId,
    string Manufacturer,
    string ModelName,
    string? Specifications);

public sealed record UpdateEquipmentModelRequest(
    Guid? CategoryId,
    string Manufacturer,
    string ModelName,
    string? Specifications);
