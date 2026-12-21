using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class WorkLogDomainTests
{
    private static readonly Guid WorkOrderId = Guid.NewGuid();
    private static readonly Guid TechnicianId = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_creates_open_record_and_validates_input()
    {
        Assert.Throws<ArgumentException>(() => WorkLog.Start(Guid.Empty, TechnicianId, Start));
        Assert.Throws<ArgumentException>(() => WorkLog.Start(WorkOrderId, Guid.Empty, Start));
        Assert.Throws<ArgumentException>(() => WorkLog.Start(WorkOrderId, TechnicianId, default));
        Assert.Throws<ArgumentException>(() => WorkLog.Start(WorkOrderId, TechnicianId, Start, new string('x', 1001)));

        var workLog = WorkLog.Start(WorkOrderId, TechnicianId, Start, "  diagnostics  ");

        Assert.True(workLog.IsOpen);
        Assert.Null(workLog.EndedAt);
        Assert.Null(workLog.Minutes);
        Assert.Equal("diagnostics", workLog.Comment);
        Assert.Equal(WorkOrderId, workLog.WorkOrderId);
        Assert.Equal(TechnicianId, workLog.TechnicianId);
        Assert.Equal(Start, workLog.StartedAt);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 59, 0)]
    [InlineData(1, 59, 1)]
    [InlineData(2, 0, 2)]
    [InlineData(125, 0, 125)]
    public void Stop_calculates_whole_minutes_floor(int minutes, int seconds, int expected)
    {
        var workLog = WorkLog.Start(WorkOrderId, TechnicianId, Start);
        var endedAt = Start.AddMinutes(minutes).AddSeconds(seconds);
        workLog.Stop(endedAt);

        Assert.False(workLog.IsOpen);
        Assert.Equal(endedAt, workLog.EndedAt);
        Assert.Equal(expected, workLog.Minutes);
    }

    [Fact]
    public void Stop_validates_end_time_and_is_not_repeatable()
    {
        var workLog = WorkLog.Start(WorkOrderId, TechnicianId, Start);

        Assert.Throws<ArgumentException>(() => workLog.Stop(Start.AddSeconds(-1)));
        Assert.Throws<ArgumentException>(() => workLog.Stop(default));
        Assert.True(workLog.IsOpen);
        Assert.Null(workLog.Minutes);

        workLog.Stop(Start.AddMinutes(10));
        Assert.Equal(10, workLog.Minutes);
        Assert.Throws<InvalidOperationException>(() => workLog.Stop(Start.AddMinutes(20)));
        Assert.Equal(10, workLog.Minutes);
    }

    [Fact]
    public void Stop_same_instant_is_allowed_and_gives_zero_minutes()
    {
        var workLog = WorkLog.Start(WorkOrderId, TechnicianId, Start);
        workLog.Stop(Start);
        Assert.Equal(0, workLog.Minutes);
    }
}
