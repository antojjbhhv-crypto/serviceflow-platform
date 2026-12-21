using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

/// <summary>
/// Work time record (M2 §10.12, §11.6, ER §WORK_LOGS with G16 amendment). A record
/// is a child of one WorkOrder and is opened by StartWorkLog (ended_at = NULL,
/// minutes = NULL) and closed by StopWorkLog: ended_at is set to the current UTC
/// time and minutes = floor((ended_at - started_at) / 60s). Manual minutes input
/// is not allowed; an open or closed record has no other mutators.
/// </summary>
public sealed class WorkLog : Entity
{
    public const int MaxCommentLength = 1000;

    private WorkLog()
        : base(Guid.NewGuid())
    {
    }

    private WorkLog(
        Guid id,
        Guid workOrderId,
        Guid technicianId,
        DateTimeOffset startedAt,
        string comment)
        : base(id)
    {
        WorkOrderId = workOrderId;
        TechnicianId = technicianId;
        StartedAt = startedAt;
        Comment = comment;
    }

    public Guid WorkOrderId { get; private set; }

    public Guid TechnicianId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public int? Minutes { get; private set; }

    public string Comment { get; private set; } = string.Empty;

    public bool IsOpen => EndedAt is null;

    public static WorkLog Start(
        Guid workOrderId,
        Guid technicianId,
        DateTimeOffset startedAt,
        string? comment = null)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new ArgumentException("Work order id must not be empty.", nameof(workOrderId));
        }

        if (technicianId == Guid.Empty)
        {
            throw new ArgumentException("Technician id must not be empty.", nameof(technicianId));
        }

        if (startedAt == default)
        {
            throw new ArgumentException("Start time is required.", nameof(startedAt));
        }

        var normalizedComment = comment?.Trim() ?? string.Empty;
        if (normalizedComment.Length > MaxCommentLength)
        {
            throw new ArgumentException($"Comment must not exceed {MaxCommentLength} characters.", nameof(comment));
        }

        return new WorkLog(Guid.NewGuid(), workOrderId, technicianId, startedAt, normalizedComment);
    }

    public void Stop(DateTimeOffset endedAt)
    {
        if (EndedAt is not null)
        {
            throw new InvalidOperationException("Work log is already stopped (WL-04).");
        }

        if (endedAt == default)
        {
            throw new ArgumentException("End time is required.", nameof(endedAt));
        }

        if (endedAt < StartedAt)
        {
            throw new ArgumentException("End time must not be earlier than start time (WL-03).", nameof(endedAt));
        }

        EndedAt = endedAt;
        Minutes = CalculateMinutes(StartedAt, endedAt);
    }

    public static int CalculateMinutes(DateTimeOffset startedAt, DateTimeOffset endedAt)
    {
        if (endedAt < startedAt)
        {
            throw new ArgumentException("End time must not be earlier than start time.", nameof(endedAt));
        }

        return (int)((endedAt - startedAt).Ticks / TimeSpan.TicksPerMinute);
    }
}
