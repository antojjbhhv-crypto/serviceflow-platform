namespace ServiceFlow.Application.Operations;

public enum AttachmentErrorCode
{
    Validation,
    TooLarge,
    UnsupportedMediaType
}

public sealed class AttachmentException : Exception
{
    public AttachmentException(AttachmentErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    public AttachmentErrorCode Code { get; }

    public static AttachmentException Validation(string message) =>
        new(AttachmentErrorCode.Validation, message);

    public static AttachmentException TooLarge(string message) =>
        new(AttachmentErrorCode.TooLarge, message);

    public static AttachmentException UnsupportedMediaType(string message) =>
        new(AttachmentErrorCode.UnsupportedMediaType, message);
}
