using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

public sealed class Attachment : Entity
{
    public const int MaxSizeBytes = 10 * 1024 * 1024;
    public const int MaxFileNameLength = 255;
    public const int MaxStorageKeyLength = 128;
    public const string PdfContentType = "application/pdf";
    public const string PngContentType = "image/png";
    public const string JpegContentType = "image/jpeg";

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.Ordinal)
    {
        PdfContentType,
        PngContentType,
        JpegContentType
    };

    private static readonly HashSet<string> AllowedEntityTypes = new(StringComparer.Ordinal)
    {
        "ServiceRequest",
        "WorkOrder",
        "Diagnostic"
    };

    private Attachment()
        : base(Guid.NewGuid())
    {
    }

    private Attachment(
        Guid id,
        string entityType,
        Guid entityId,
        string fileName,
        string contentType,
        int sizeBytes,
        string storageKey,
        Guid uploadedBy,
        DateTimeOffset createdAt)
        : base(id)
    {
        EntityType = entityType;
        EntityId = entityId;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageKey = storageKey;
        UploadedBy = uploadedBy;
        CreatedAt = createdAt;
    }

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public int SizeBytes { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;

    public Guid UploadedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Attachment Create(
        string entityType,
        Guid entityId,
        string fileName,
        string contentType,
        int sizeBytes,
        string storageKey,
        Guid uploadedBy)
    {
        var normalizedEntityType = entityType?.Trim() ?? string.Empty;
        if (!AllowedEntityTypes.Contains(normalizedEntityType))
        {
            throw new ArgumentException("Unsupported attachment entity type.", nameof(entityType));
        }

        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Attachment entity id must not be empty.", nameof(entityId));
        }

        var normalizedFileName = fileName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedFileName))
        {
            throw new ArgumentException("Attachment file name must not be empty.", nameof(fileName));
        }

        if (normalizedFileName.Length > MaxFileNameLength)
        {
            throw new ArgumentException("Attachment file name is too long.", nameof(fileName));
        }

        var normalizedContentType = contentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedContentTypes.Contains(normalizedContentType))
        {
            throw new ArgumentException("Unsupported attachment content type.", nameof(contentType));
        }

        if (sizeBytes <= 0 || sizeBytes > MaxSizeBytes)
        {
            throw new ArgumentException("Attachment size must be between 1 byte and 10 MB.", nameof(sizeBytes));
        }

        var normalizedStorageKey = storageKey?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedStorageKey) ||
            normalizedStorageKey.Length > MaxStorageKeyLength)
        {
            throw new ArgumentException("Attachment storage key is invalid.", nameof(storageKey));
        }

        if (uploadedBy == Guid.Empty)
        {
            throw new ArgumentException("Uploaded-by user id must not be empty.", nameof(uploadedBy));
        }

        return new Attachment(
            Guid.NewGuid(),
            normalizedEntityType,
            entityId,
            normalizedFileName,
            normalizedContentType,
            sizeBytes,
            normalizedStorageKey,
            uploadedBy,
            DateTimeOffset.UtcNow);
    }
}
