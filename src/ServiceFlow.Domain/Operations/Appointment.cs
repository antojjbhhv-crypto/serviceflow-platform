using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

public enum AppointmentStatus
{
    Planned,
    Confirmed,
    Cancelled
}

/// <summary>
/// Scheduling aggregate (M2 §11.7, ER §4.4/§6.1). An appointment belongs to one
/// work order and one technician; ends_at must be greater than starts_at (XA-07).
/// Non-cancelled appointments of one technician must not overlap (XA-08): the
/// application checks first and the database exclusion constraint is the final
/// guard. CANCELLED is terminal (reschedule/cancel again -> conflict).
/// </summary>
public sealed class Appointment : Entity
{
    public const int MaxNoteLength = 1000;

    private Appointment()
        : base(Guid.NewGuid())
    {
    }

    private Appointment(
        Guid id,
        Guid workOrderId,
        Guid technicianId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string note)
        : base(id)
    {
        WorkOrderId = workOrderId;
        TechnicianId = technicianId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Status = AppointmentStatus.Planned;
        Note = note;
    }

    public Guid WorkOrderId { get; private set; }

    public Guid TechnicianId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public DateTimeOffset EndsAt { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public string Note { get; private set; } = string.Empty;

    public static Appointment Create(
        Guid workOrderId,
        Guid technicianId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? note = null)
    {
        if (workOrderId == Guid.Empty)
        {
            throw new ArgumentException("Work order id must not be empty.", nameof(workOrderId));
        }

        if (technicianId == Guid.Empty)
        {
            throw new ArgumentException("Technician id must not be empty.", nameof(technicianId));
        }

        if (startsAt == default)
        {
            throw new ArgumentException("Start time is required.", nameof(startsAt));
        }

        EnsureInterval(startsAt, endsAt);

        return new Appointment(
            Guid.NewGuid(),
            workOrderId,
            technicianId,
            startsAt,
            endsAt,
            NormalizeNote(note));
    }

    public void Reschedule(DateTimeOffset startsAt, DateTimeOffset endsAt, string? note = null)
    {
        EnsureActive();
        if (startsAt == default)
        {
            throw new ArgumentException("Start time is required.", nameof(startsAt));
        }

        EnsureInterval(startsAt, endsAt);
        StartsAt = startsAt;
        EndsAt = endsAt;

        if (note is not null)
        {
            Note = NormalizeNote(note);
        }
    }

    public void Cancel()
    {
        EnsureActive();
        Status = AppointmentStatus.Cancelled;
    }

    private void EnsureActive()
    {
        if (Status == AppointmentStatus.Cancelled)
        {
            throw new InvalidOperationException("Appointment is cancelled and terminal (TERMINAL_STATE).");
        }
    }

    private static void EnsureInterval(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        if (endsAt <= startsAt)
        {
            throw new ArgumentException("Appointment must end after it starts (XA-07).", nameof(endsAt));
        }
    }

    private static string NormalizeNote(string? note)
    {
        var normalized = note?.Trim() ?? string.Empty;
        if (normalized.Length > MaxNoteLength)
        {
            throw new ArgumentException($"Note must not exceed {MaxNoteLength} characters.", nameof(note));
        }

        return normalized;
    }
}
