using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

/// <summary>
/// In-system notification (ER §NOTIFICATIONS, S8.1): a display of an event for one
/// recipient user, not a source of truth. Marking read is idempotent and only the
/// recipient may do it.
/// </summary>
public sealed class Notification : Entity
{
    private Notification()
        : base(Guid.NewGuid())
    {
    }

    private Notification(
        Guid id,
        Guid userId,
        string type,
        string title,
        string body,
        string entityType,
        Guid entityId,
        DateTimeOffset createdAt)
        : base(id)
    {
        UserId = userId;
        Type = type;
        Title = title;
        Body = body;
        EntityType = entityType;
        EntityId = entityId;
        CreatedAt = createdAt;
    }

    public Guid UserId { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Notification Create(
        Guid userId,
        string type,
        string title,
        string body,
        string entityType,
        Guid entityId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Recipient user id must not be empty.", nameof(userId));
        }

        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Entity id must not be empty.", nameof(entityId));
        }

        return new Notification(
            Guid.NewGuid(),
            userId,
            Required(type, 100, nameof(type)),
            Required(title, 200, nameof(title)),
            Required(body, 1000, nameof(body)),
            Required(entityType, 100, nameof(entityType)),
            entityId,
            DateTimeOffset.UtcNow);
    }

    public void MarkRead(DateTimeOffset readAt)
    {
        if (ReadAt is not null)
        {
            return;
        }

        ReadAt = readAt;
    }

    private static string Required(string? value, int maxLength, string name)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Value is required.", name);
        }

        if (normalized.Length > maxLength)
        {
            throw new ArgumentException($"Value must not exceed {maxLength} characters.", name);
        }

        return normalized;
    }
}
