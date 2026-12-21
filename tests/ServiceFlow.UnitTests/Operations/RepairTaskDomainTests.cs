using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class RepairTaskDomainTests
{
    private static readonly Guid WorkOrderId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_validates_ids_description_hours_and_key_pair()
    {
        Assert.Throws<ArgumentException>(() => RepairTask.Create(Guid.Empty, "Work", 1m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, " ", 1m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, null, 1m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, new string('x', 1001), 1m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, "Work", -0.01m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, "Work", RepairTask.MaxPlannedHours + 1m, Now));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, "Work", 1m, Now, "key-only"));
        Assert.Throws<ArgumentException>(() => RepairTask.Create(WorkOrderId, "Work", 1m, Now, null, new string('a', 64)));

        var task = RepairTask.Create(WorkOrderId, "  Replace fan  ", 1.239m, Now);
        Assert.Equal("Replace fan", task.Description);
        Assert.Equal(1.24m, task.PlannedHours);
        Assert.Equal(1.24m, decimal.Round(1.239m, 2));
        Assert.Equal(RepairTaskStatus.Planned, task.Status);
        Assert.Equal(WorkOrderId, task.WorkOrderId);
        Assert.Null(task.ActualHours);
        Assert.Equal(Now, task.CreatedAt);
        Assert.Null(task.ClientKey);
        Assert.True(task.IsOpen);
        Assert.False(task.IsTerminal);
        Assert.Equal("PLANNED", RepairTask.ToApiStatus(task.Status));
    }

    [Fact]
    public void Create_with_client_key_requires_valid_fingerprint_pair()
    {
        var key = "repair-task-key-0001";
        var task = RepairTask.Create(WorkOrderId, "Work", 2m, Now, key, new string('a', 64));
        Assert.Equal(key, task.ClientKey);
        Assert.Equal(new string('a', 64), task.RequestFingerprint);

        Assert.False(RepairTask.IsValidClientKey(null));
        Assert.False(RepairTask.IsValidClientKey("short"));
        Assert.False(RepairTask.IsValidClientKey(new string('k', 129)));
        Assert.False(RepairTask.IsValidClientKey("repair-task,key-0001"));
        Assert.False(RepairTask.IsValidClientKey("repair task key 0001"));
        Assert.True(RepairTask.IsValidClientKey("repair-task-key-0001"));
        Assert.True(RepairTask.IsValidClientKey(new string('k', 128)));
    }

    [Fact]
    public void Status_commands_follow_the_g15_matrix()
    {
        var task = RepairTask.Create(WorkOrderId, "Work", 1m, Now);

        task.Start();
        Assert.Equal(RepairTaskStatus.InProgress, task.Status);
        Assert.True(task.IsOpen);

        // Start twice: INVALID_STATE with domain details
        var startAgain = Assert.Throws<InvalidOperationException>(() => task.Start());
        Assert.Contains("INVALID_STATE", startAgain.Message, StringComparison.Ordinal);
        Assert.Contains("current_status=IN_PROGRESS", startAgain.Message, StringComparison.Ordinal);
        Assert.Contains("expected_target_status=IN_PROGRESS", startAgain.Message, StringComparison.Ordinal);
        Assert.Contains("CompleteRepairTask", startAgain.Message, StringComparison.Ordinal);

        task.Complete();
        Assert.Equal(RepairTaskStatus.Completed, task.Status);
        Assert.True(task.IsTerminal);
        Assert.False(task.IsOpen);

        // Terminal states have no transitions
        var completeAgain = Assert.Throws<InvalidOperationException>(() => task.Complete());
        Assert.Contains("TERMINAL_STATE", completeAgain.Message, StringComparison.Ordinal);
        Assert.Contains("current_status=COMPLETED", completeAgain.Message, StringComparison.Ordinal);
        Assert.Contains("expected_target_status=COMPLETED", completeAgain.Message, StringComparison.Ordinal);

        var cancelCompleted = Assert.Throws<InvalidOperationException>(() => task.Cancel("reason"));
        Assert.Contains("TERMINAL_STATE", cancelCompleted.Message, StringComparison.Ordinal);

        var updateCompleted = Assert.Throws<InvalidOperationException>(() => task.Update("Other", 2m));
        Assert.Contains("TERMINAL_STATE", updateCompleted.Message, StringComparison.Ordinal);

        var startCompleted = Assert.Throws<InvalidOperationException>(() => task.Start());
        Assert.Contains("TERMINAL_STATE", startCompleted.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Planned_task_cannot_be_completed_directly_and_can_be_updated_until_started()
    {
        var task = RepairTask.Create(WorkOrderId, "Work", 1m, Now);

        var directComplete = Assert.Throws<InvalidOperationException>(() => task.Complete());
        Assert.Contains("INVALID_STATE", directComplete.Message, StringComparison.Ordinal);
        Assert.Contains("PLANNED->COMPLETED", directComplete.Message, StringComparison.Ordinal);
        Assert.Contains("allowed_commands=StartRepairTask,CancelRepairTask,UpdateRepairTask", directComplete.Message, StringComparison.Ordinal);

        task.Update("  Replace fan and cable  ", 2.5m);
        Assert.Equal("Replace fan and cable", task.Description);
        Assert.Equal(2.5m, task.PlannedHours);
        Assert.Equal(RepairTaskStatus.Planned, task.Status);

        Assert.Throws<ArgumentException>(() => task.Update("", 2.5m));
        Assert.Throws<ArgumentException>(() => task.Update("Work", -1m));

        task.Start();
        var updateStarted = Assert.Throws<InvalidOperationException>(() => task.Update("Other", 3m));
        Assert.Contains("INVALID_STATE", updateStarted.Message, StringComparison.Ordinal);
        Assert.Equal("Replace fan and cable", task.Description);
        Assert.Equal(2.5m, task.PlannedHours);

        task.Complete();
        Assert.Equal("COMPLETED", RepairTask.ToApiStatus(task.Status));
    }

    [Fact]
    public void Cancel_requires_a_reason_and_is_terminal_from_planned_and_in_progress()
    {
        var planned = RepairTask.Create(WorkOrderId, "Work", 1m, Now);
        Assert.Throws<ArgumentException>(() => planned.Cancel(null));
        Assert.Throws<ArgumentException>(() => planned.Cancel("   "));
        Assert.Throws<ArgumentException>(() => planned.Cancel(new string('r', 1001)));
        Assert.Equal(RepairTaskStatus.Planned, planned.Status);

        planned.Cancel("  no longer needed  ");
        Assert.Equal(RepairTaskStatus.Cancelled, planned.Status);
        Assert.True(planned.IsTerminal);
        Assert.Throws<InvalidOperationException>(() => planned.Cancel("again"));
        Assert.Throws<InvalidOperationException>(() => planned.Start());
        Assert.Throws<InvalidOperationException>(() => planned.Update("x", 1m));

        var inProgress = RepairTask.Create(WorkOrderId, "Work", 1m, Now);
        inProgress.Start();
        inProgress.Cancel("WORK_ORDER_CANCELLED");
        Assert.Equal(RepairTaskStatus.Cancelled, inProgress.Status);

        var systemCode = RepairTask.NormalizeReason("  WORK_ORDER_REJECTED ");
        Assert.Equal("WORK_ORDER_REJECTED", systemCode);
    }

    [Fact]
    public void Api_status_names_are_upper_case_and_exhaustive()
    {
        Assert.Equal("PLANNED", RepairTask.ToApiStatus(RepairTaskStatus.Planned));
        Assert.Equal("IN_PROGRESS", RepairTask.ToApiStatus(RepairTaskStatus.InProgress));
        Assert.Equal("COMPLETED", RepairTask.ToApiStatus(RepairTaskStatus.Completed));
        Assert.Equal("CANCELLED", RepairTask.ToApiStatus(RepairTaskStatus.Cancelled));
    }
}
