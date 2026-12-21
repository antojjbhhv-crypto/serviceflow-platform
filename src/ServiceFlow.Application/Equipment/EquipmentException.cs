namespace ServiceFlow.Application.Equipment;

public enum EquipmentErrorCode
{
    NotFound,
    Precondition,
    Conflict,
    Validation
}

public sealed class EquipmentException : Exception
{
    public EquipmentException(EquipmentErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    public EquipmentErrorCode Code { get; }

    public static EquipmentException NotFound(string message) =>
        new(EquipmentErrorCode.NotFound, message);

    public static EquipmentException Precondition(string message) =>
        new(EquipmentErrorCode.Precondition, message);

    public static EquipmentException Conflict(string message) =>
        new(EquipmentErrorCode.Conflict, message);

    public static EquipmentException Validation(string message) =>
        new(EquipmentErrorCode.Validation, message);
}
