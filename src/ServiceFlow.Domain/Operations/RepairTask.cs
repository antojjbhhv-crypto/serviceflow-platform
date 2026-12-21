using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

/// <summary>
/// Repair task statuses (G15 rev 11 §5.4): PLANNED, IN_PROGRESS, COMPLETED,
/// CANCELLED. Stored and exposed in upper case. COMPLETED and CANCELLED are
/// terminal; PLANNED -> COMPLETED is not allowed.
/// </summary>
public enum RepairTaskStatus
{
    Planned,
    InProgress,
    Completed,
    Cancelled
}

/// <summary>
/// Repair task (M2 §10.11, §11.6, G15 rev 11 §5.4, ER §REPAIR_TASKS with the
/// S5.3 amendment). A child entity of one WorkOrder without its own aggregate
/// lifecycle; the WorkOrder root is always locked before the task. Status
/// changes only through the domain commands Start/Complete/Cancel; description
/// and planned hours are editable only while the task is PLANNED.
/// </summary>
public sealed class RepairTask : Entity
{
    public const int MaxDescriptionLength = 1000;

    public const int MaxReasonLength = 1000;

    public const int MinClientKeyLength = 16;

    public const int MaxClientKeyLength = 128;

    public const decimal MaxPlannedHours = 99999999.99m;

    private RepairTask()
        : base(Guid.NewGuid())
    {
    }

    private RepairTask(Guid id, Guid workOrderId, string description, decimal plannedHours, DateTimeOffset createdAt)
        : base(id)
    {
        WorkOrderId = workOrderId;
        Description = description;
        PlannedHours = plannedHours;
        Status = RepairTaskStatus.Planned;
        CreatedAt = createdAt;
    }

    public Guid WorkOrderId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal PlannedHours { get; private set; }

    public decimal? ActualHours { get; private set; }

    public RepairTaskStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string? ClientKey { get; private set; }

    public string? RequestFingerprint { get; private set; }

    public bool IsOpen => Status is RepairTaskStatus.Planned or RepairTaskStatus.InProgress;

    public bool IsTerminal => Status is RepairTaskStatus.Completed or RepairTaskStatus.Cancelled;

    public static RepairTask Create(
        Guid workOrderId,
        string? description,
        decimal plannedHours,
        DateTimeOffset createdAt,
        string? clientKey = null,
        string? requestFingerprint = null)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new ArgumentException("Work order id must not be empty.", nameof(workOrderId));
        }

        if (createdAt == default)
        {
            throw new ArgumentException("Creation time is required.", nameof(createdAt));
        }

        var normalizedDescription = NormalizeDescription(description);
        var normalizedHours = NormalizeHours(plannedHours);

        if ((clientKey is null) != (requestFingerprint is null))
        {
            throw new ArgumentException("Client key and request fingerprint must be provided together.", nameof(clientKey));
        }

        var task = new RepairTask(Guid.NewGuid(), workOrderId, normalizedDescription, normalizedHours, createdAt)
        {
            ClientKey = clientKey,
            RequestFingerprint = requestFingerprint
        };
        return task;
    }

    public void Update(string? description, decimal plannedHours)
    {
        RequireStatusForUpdate();
        var normalizedDescription = NormalizeDescription(description);
        var normalizedHours = NormalizeHours(plannedHours);
        Description = normalizedDescription;
        PlannedHours = normalizedHours;
    }

    public void Start()
    {
        EnsureTransition(RepairTaskStatus.Planned, RepairTaskStatus.InProgress);
        Status = RepairTaskStatus.InProgress;
    }

    public void Complete()
    {
        EnsureTransition(RepairTaskStatus.InProgress, RepairTaskStatus.Completed);
        Status = RepairTaskStatus.Completed;
    }

    /// <summary>
    /// Cancels the task from PLANNED or IN_PROGRESS. The reason is validated here
    /// and stored in audit_logs by the application layer (G15 §5.7: ER has no
    /// cancel_reason column for repair_tasks). System reason codes are
    /// WORK_ORDER_CANCELLED / WORK_ORDER_REJECTED.
    /// </summary>
    public void Cancel(string? reason)
    {
        if (IsTerminal)
        {
            throw new InvalidOperationException(
                $"Repair task {Id} is already {ToApiStatus(Status)}; cancel is not allowed (TERMINAL_STATE).");
        }

        _ = NormalizeReason(reason);
        Status = RepairTaskStatus.Cancelled;
    }

    public static string NormalizeDescription(string? description)
    {
        var normalized = description?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Description is required.", nameof(description));
        }

        if (normalized.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"Description must not exceed {MaxDescriptionLength} characters.",
                nameof(description));
        }

        return normalized;
    }

    public static decimal NormalizeHours(decimal plannedHours)
    {
        if (plannedHours < 0)
        {
            throw new ArgumentException("Planned hours must not be negative.", nameof(plannedHours));
        }

        if (plannedHours > MaxPlannedHours)
        {
            throw new ArgumentException("Planned hours exceed the supported range.", nameof(plannedHours));
        }

        return decimal.Round(plannedHours, 2);
    }

    public static string NormalizeReason(string? reason)
    {
        var normalized = reason?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Reason is required.", nameof(reason));
        }

        if (normalized.Length > MaxReasonLength)
        {
            throw new ArgumentException($"Reason must not exceed {MaxReasonLength} characters.", nameof(reason));
        }

        return normalized;
    }

    /// <summary>
    /// RepairTask-Key format (owner decision 2026-12-17): 16..128 visible ASCII
    /// characters except comma, the same rule as the G5 Idempotency-Key.
    /// </summary>
    public static bool IsValidClientKey(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length is < MinClientKeyLength or > MaxClientKeyLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is >= (char)0x21 and <= (char)0x2B ||
                character is >= (char)0x2D and <= (char)0x7E)
            {
                continue;
            }

            return false;
        }

        return true;
    }

    public static string ToApiStatus(RepairTaskStatus status) => status switch
    {
        RepairTaskStatus.Planned => "PLANNED",
        RepairTaskStatus.InProgress => "IN_PROGRESS",
        RepairTaskStatus.Completed => "COMPLETED",
        RepairTaskStatus.Cancelled => "CANCELLED",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown repair task status.")
    };

    private void RequireStatusForUpdate()
    {
        if (Status == RepairTaskStatus.Planned)
        {
            return;
        }

        if (IsTerminal)
        {
            throw new InvalidOperationException(
                $"Repair task {Id} is {ToApiStatus(Status)}; update is not allowed (TERMINAL_STATE).");
        }

        throw new InvalidOperationException(
            $"Repair task {Id} is already {ToApiStatus(Status)}; update is allowed only in PLANNED (INVALID_STATE).");
    }

    private void EnsureTransition(RepairTaskStatus from, RepairTaskStatus to)
    {
        if (Status == from)
        {
            return;
        }

        var current = ToApiStatus(Status);
        var target = ToApiStatus(to);

        if (IsTerminal)
        {
            throw new InvalidOperationException(
                $"Repair task {Id} is {current}; transition to {target} is not allowed " +
                $"(TERMINAL_STATE; current_status={current}; expected_target_status={target}; allowed_commands=none).");
        }

        throw new InvalidOperationException(
            $"Repair task {Id} cannot transition {current}->{target} " +
            $"(INVALID_STATE; current_status={current}; expected_target_status={target}; " +
            $"allowed_commands={AllowedCommands(Status)}).");
    }

    private static string AllowedCommands(RepairTaskStatus status) => status switch
    {
        RepairTaskStatus.Planned => "StartRepairTask,CancelRepairTask,UpdateRepairTask",
        RepairTaskStatus.InProgress => "CompleteRepairTask,CancelRepairTask",
        _ => "none"
    };
}
