using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class OperationsLifecycleTests
{
    [Fact]
    public void WorkOrder_follows_the_happy_path()
    {
        var order = WorkOrder.Create("WO-1", Guid.NewGuid());

        order.StartDiagnosis();
        order.CompleteDiagnosis("Faulty SSD", 1500m, 4500m);
        order.ApproveEstimate();
        order.Schedule(Guid.NewGuid(), "Technician", DateTimeOffset.UtcNow.AddHours(1));
        order.Start();
        order.Complete("SSD replaced", 90);
        order.PassQualityCheck();
        order.Deliver();

        Assert.Equal(WorkOrderStatus.Delivered, order.Status);
        Assert.Equal(6000m, order.TotalCost);
        Assert.Equal(90, order.WarrantyDays);
    }

    [Fact]
    public void WorkOrder_rejects_out_of_order_transitions()
    {
        var order = WorkOrder.Create("WO-2", Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => order.Start());
        Assert.Throws<InvalidOperationException>(() => order.Complete("done", 30));
    }

    [Fact]
    public void WorkOrder_quality_failure_moves_to_rework()
    {
        var order = WorkOrder.Create("WO-3", Guid.NewGuid());
        order.StartDiagnosis();
        order.CompleteDiagnosis("Fan", 100m, 200m);
        order.ApproveEstimate();
        order.Schedule(Guid.NewGuid(), "Technician", DateTimeOffset.UtcNow);
        order.Start();
        order.Complete("Fan replaced", 30);

        Assert.Throws<ArgumentException>(() => order.FailQualityCheck("  "));
        Assert.Throws<ArgumentException>(() => order.FailQualityCheck(new string('r', 1001)));
        order.FailQualityCheck("Fan not fixed");

        Assert.Equal(WorkOrderStatus.Rework, order.Status);
        order.Start();
        Assert.Equal(WorkOrderStatus.InProgress, order.Status);
    }

    [Fact]
    public void ServiceRequest_requires_resolution_before_close()
    {
        var request = ServiceRequest.Create(
            "REQ-1",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Broken",
            ServicePriority.High,
            Guid.NewGuid());

        request.Triage(Guid.NewGuid());
        request.Accept();
        request.Start();

        Assert.Throws<InvalidOperationException>(() => request.Close("Resolved is required"));

        request.Resolve();
        request.Close("Repair completed");

        Assert.Equal(ServiceRequestStatus.Closed, request.Status);
        Assert.NotNull(request.ClosedAt);
    }


    [Fact]
    public void ServiceRequest_cannot_skip_triage()
    {
        var request = ServiceRequest.Create(
            "REQ-2",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Broken",
            ServicePriority.Normal,
            Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => request.Accept());
    }

    [Fact]
    public void WorkOrder_cannot_start_directly_after_estimate_approval()
    {
        var order = WorkOrder.Create("WO-4", Guid.NewGuid());
        order.StartDiagnosis();
        order.CompleteDiagnosis("Faulty power supply", 100m, 200m);
        order.ApproveEstimate();

        Assert.Throws<InvalidOperationException>(() => order.Start());
    }

    [Fact]
    public void WorkOrder_assign_technician_keeps_draft_status_and_rejects_terminal_states()
    {
        var technicianId = Guid.NewGuid();
        var order = WorkOrder.Create("WO-ASSIGN", Guid.NewGuid());

        order.AssignTechnician(technicianId, "Real Technician");

        Assert.Equal(WorkOrderStatus.Draft, order.Status);
        Assert.Equal(technicianId, order.TechnicianId);
        Assert.Equal("Real Technician", order.TechnicianName);

        Assert.Throws<ArgumentException>(() => order.AssignTechnician(Guid.Empty, "Empty"));
        Assert.Throws<ArgumentException>(() => order.AssignTechnician(Guid.NewGuid(), "  "));

        var cancelledBy = Guid.NewGuid();
        var cancelledAt = DateTimeOffset.UtcNow;
        order.Cancel("SERVICE_CENTER", "OTHER", "Customer request", cancelledBy, cancelledAt);
        Assert.Equal("SERVICE_CENTER", order.CancelInitiator);
        Assert.Equal("OTHER", order.CancelReasonCode);
        Assert.Equal(cancelledBy, order.CancelledBy);
        Assert.Equal(cancelledAt, order.CancelledAt);
        Assert.Equal("Customer request", order.CancelReason);
        Assert.Throws<InvalidOperationException>(() => order.AssignTechnician(Guid.NewGuid(), "Late Technician"));
    }

    [Fact]
    public void WorkOrder_cancellation_requires_valid_initiator_reason_and_actor()
    {
        var order = WorkOrder.Create("WO-CANCEL-METADATA", Guid.NewGuid());
        Assert.Throws<ArgumentException>(() => order.Cancel("UNKNOWN", "OTHER", "reason", Guid.NewGuid(), DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => order.Cancel("SERVICE_CENTER", "UNKNOWN", "reason", Guid.NewGuid(), DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => order.Cancel("SERVICE_CENTER", "OTHER", "reason", Guid.Empty, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => order.Cancel("SERVICE_CENTER", "OTHER", " ", Guid.NewGuid(), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Customer_cancellation_closes_a_non_resolved_request_with_reason()
    {
        var request = ServiceRequest.Create(
            "REQ-CUSTOMER-CANCEL", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Broken", ServicePriority.Normal, Guid.NewGuid());
        request.Triage(Guid.NewGuid());
        request.Accept();
        request.CloseForCustomerCancellation("Customer declined repair");

        Assert.Equal(ServiceRequestStatus.Closed, request.Status);
        Assert.Equal("Customer declined repair", request.ClosedReason);
        Assert.NotNull(request.ClosedAt);
    }

    [Fact]
    public void Pending_reservation_can_be_cancelled_or_late_released()
    {
        var reservation = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);

        reservation.MarkCancelled("work order cancelled");
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);

        reservation.MarkCancelled("repeat");
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);

        var late = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        Assert.True(late.TryMarkCancellationRelease("1c-res-late", "late confirmation"));
        Assert.Equal(ReservationStatus.PendingRelease, late.Status);
        Assert.Equal("1c-res-late", late.ExternalReservationId);
        Assert.False(late.TryMarkCancellationRelease("1c-res-late-2", "repeat"));

        var reserved = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        reserved.MarkReserved("1c-res-1");
        Assert.Throws<InvalidOperationException>(() => reserved.MarkCancelled("not allowed"));
    }

    [Fact]
    public void Reservation_finalization_is_applied_only_once()
    {
        var reservation = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);

        Assert.True(reservation.TryMarkReserved("1c-res-1"));
        Assert.False(reservation.TryMarkReserved("1c-res-2"));
        Assert.False(reservation.TryMarkFailed("late failure"));
        Assert.Equal("1c-res-1", reservation.ExternalReservationId);
    }

    [Fact]
    public void Release_can_be_retried_after_failure()
    {
        var reservation = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        reservation.TryMarkReserved("1c-res-1");
        reservation.MarkPendingRelease();
        reservation.MarkReleaseFailed("timeout");

        reservation.MarkPendingRelease();
        reservation.MarkReleased();

        Assert.Equal(ReservationStatus.Released, reservation.Status);
    }

    [Fact]
    public void Late_external_release_handle_is_persisted_and_cleared_only_after_confirmation()
    {
        var reservation = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 1);
        reservation.MarkCancelled("work order cancelled while 1C request was in flight");

        reservation.RecordLateExternalReservation("1c-late-1");
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        Assert.Equal("1c-late-1", reservation.ExternalReservationId);

        // Repeating the same late confirmation is safe; a different external id is not.
        reservation.RecordLateExternalReservation("1c-late-1");
        Assert.Throws<InvalidOperationException>(
            () => reservation.RecordLateExternalReservation("1c-late-2"));

        reservation.MarkLateExternalReservationReleased();
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        Assert.Equal(string.Empty, reservation.ExternalReservationId);
        Assert.Throws<InvalidOperationException>(reservation.MarkLateExternalReservationReleased);
    }

    [Fact]
    public void PartReservation_tracks_external_reservation()
    {
        var reservation = PartReservation.Create(Guid.NewGuid(), Guid.NewGuid(), 2);

        reservation.MarkReserved("1c-res-1");

        Assert.Equal(ReservationStatus.Reserved, reservation.Status);
        Assert.Equal("1c-res-1", reservation.ExternalReservationId);

        reservation.Release();
        Assert.Equal(ReservationStatus.Released, reservation.Status);
    }
}
