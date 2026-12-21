using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class AppointmentDomainTests
{
    private static readonly Guid WorkOrderId = Guid.NewGuid();
    private static readonly Guid TechnicianId = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_requires_valid_interval_ids_and_note_length()
    {
        Assert.Throws<ArgumentException>(() => Appointment.Create(WorkOrderId, TechnicianId, Start, Start));
        Assert.Throws<ArgumentException>(() => Appointment.Create(WorkOrderId, TechnicianId, Start, Start.AddMinutes(-1)));
        Assert.Throws<ArgumentException>(() => Appointment.Create(Guid.Empty, TechnicianId, Start, Start.AddHours(1)));
        Assert.Throws<ArgumentException>(() => Appointment.Create(WorkOrderId, Guid.Empty, Start, Start.AddHours(1)));
        Assert.Throws<ArgumentException>(() => Appointment.Create(WorkOrderId, TechnicianId, default, Start.AddHours(1)));
        Assert.Throws<ArgumentException>(() => Appointment.Create(WorkOrderId, TechnicianId, Start, Start.AddHours(1), new string('x', 1001)));

        var appointment = Appointment.Create(WorkOrderId, TechnicianId, Start, Start.AddHours(1), "  call ahead  ");
        Assert.Equal(AppointmentStatus.Planned, appointment.Status);
        Assert.Equal("call ahead", appointment.Note);
        Assert.Equal(WorkOrderId, appointment.WorkOrderId);
        Assert.Equal(TechnicianId, appointment.TechnicianId);
    }

    [Fact]
    public void Reschedule_moves_interval_and_keeps_note_when_omitted()
    {
        var appointment = Appointment.Create(WorkOrderId, TechnicianId, Start, Start.AddHours(1), "first");
        appointment.Reschedule(Start.AddHours(2), Start.AddHours(3));

        Assert.Equal(Start.AddHours(2), appointment.StartsAt);
        Assert.Equal(Start.AddHours(3), appointment.EndsAt);
        Assert.Equal("first", appointment.Note);
        Assert.Equal(AppointmentStatus.Planned, appointment.Status);

        appointment.Reschedule(Start.AddHours(4), Start.AddHours(5), "second");
        Assert.Equal("second", appointment.Note);

        Assert.Throws<ArgumentException>(() => appointment.Reschedule(Start, Start));
        Assert.Throws<ArgumentException>(() => appointment.Reschedule(default, Start.AddHours(1)));
    }

    [Fact]
    public void Cancel_is_terminal()
    {
        var appointment = Appointment.Create(WorkOrderId, TechnicianId, Start, Start.AddHours(1));
        appointment.Cancel();
        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);

        Assert.Throws<InvalidOperationException>(() => appointment.Cancel());
        Assert.Throws<InvalidOperationException>(() => appointment.Reschedule(Start.AddHours(1), Start.AddHours(2)));
    }
}
